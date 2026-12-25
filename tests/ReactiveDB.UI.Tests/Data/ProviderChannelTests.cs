// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Diagnostics;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks the execution scope that relational sources give to each editor.</summary>
public sealed class ProviderChannelTests
{
    /// <summary>Creates a table with one row.</summary>
    private const string Setup = "CREATE TABLE items(id INTEGER PRIMARY KEY, name VARCHAR(20)); INSERT INTO items VALUES (1, 'one')";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) AS n FROM items";

    /// <summary>Returns a billion rows, which no test can wait for.</summary>
    private const string Endless = $"{ServerSql.Numbers} SELECT a.i AS i, b.i AS j FROM n AS a, n AS b, n AS c";

    /// <summary>Returns one row after far too long.</summary>
    private const string Slow = $"{ServerSql.Numbers} SELECT sum(a.i + b.i + c.i) AS n FROM n AS a, n AS b, n AS c";

    /// <summary>Outcome of a statement that changed one row.</summary>
    private const string Affected = "affected 1";

    /// <summary>Rows kept by the limit checks.</summary>
    private const int Limit = 10;

    /// <summary>Key of the second row.</summary>
    private const long Second = 2;

    /// <summary>Time that a statement runs before it is stopped.</summary>
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(300);

    /// <summary>Longest time that stopping may take.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(20);

    /// <summary>Statements report rows, empty results with their columns, and changes in order.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportsEveryOutcome(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        await Assert.That(await ChannelReader.RunAsync(channel, Setup)).EndsWith(Affected);
        const string script = """
            INSERT INTO items VALUES (2, 'two; three'), (3, NULL); -- a comment; with a semicolon
            SELECT id, name FROM items ORDER BY id;
            UPDATE items SET name = 'x' WHERE id > 1;
            SELECT id FROM items WHERE id > 5; SELECT 1 AS a, 2 AS b;
            DELETE FROM items WHERE id = 3;
            """;
        await Assert.That(await ChannelReader.RunAsync(channel, script)).IsEqualTo("""
            affected 2
            id,name: 1|one;2|two; three;3|NULL
            affected 2
            id: 
            a,b: 1|2
            affected 1
            """);
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT 1 AS a; SELECT id FROM items WHERE id > 5;")).IsEqualTo("a: 1\nid: ");
        await Assert.That(await ChannelReader.RunAsync(channel, " -- nothing\n;")).IsEmpty();
    }

    /// <summary>Temporary tables and transactions last from one script to the next, apart from other connections.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task KeepsState(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        await Assert.That(channel.InTransaction).IsFalse();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Setup}; CREATE TEMPORARY TABLE scratch(t INTEGER)"));
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, "BEGIN"));
        await Assert.That(channel.InTransaction).IsTrue();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, "INSERT INTO items VALUES (2, 'two'); INSERT INTO scratch VALUES (7)"));
        await Assert.That(await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Count}; SELECT t FROM scratch"))).IsEqualTo("n: 2\nt: 7");

        // A reader of a SQL Server waits for the row of the open transaction unless it asks to pass over it.
        await Assert.That(await SessionReader.TextAsync(scope.Session, adapter is Servers.SqlServer ? $"{Count} WITH (READPAST)" : Count)).IsEqualTo("1");
        await Assert.That(channel.InTransaction).IsTrue();
        _ = await ChannelReader.RunAsync(channel, "ROLLBACK");
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Count}; SELECT t FROM scratch"))).IsEqualTo("n: 1\nt: ");
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, "BEGIN; INSERT INTO items VALUES (2, 'two'); COMMIT"));
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("2");
    }

    /// <summary>Closing an editor undoes its open transaction and releases its locks.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ClosingUndoesTransaction(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, "BEGIN; UPDATE items SET name = 'x'"));
        await channel.DisposeAsync();
        await channel.DisposeAsync();
        await Assert.That(() => ChannelReader.RunAsync(channel, Count)).Throws<ObjectDisposedException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, "UPDATE items SET name = 'y' WHERE name = 'one'")).IsEqualTo(Affected);
    }

    /// <summary>A long result stops at the limit without receiving the rest, and later statements still run.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task StopsAtLimit(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        var started = Stopwatch.GetTimestamp();
        await Assert.That(await ChannelReader.CountAsync(channel, ServerSql.For(adapter, $"{Endless}; {Endless}; SELECT 1 AS a"), Limit)).IsEqualTo("11 11 1");
        await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(Soon);
        const string script = $"{ServerSql.Numbers} SELECT i FROM n; INSERT INTO items VALUES (2, 'two'); {Count}";
        await Assert.That(await ChannelReader.CountAsync(channel, ServerSql.For(adapter, script), Limit)).IsEqualTo("11 affected 1 1");
        const string counted = $"{ServerSql.Numbers} SELECT count(*) AS n FROM (SELECT i FROM n) AS s";
        await Assert.That(await ChannelReader.RunAsync(channel, ServerSql.For(adapter, counted), new(Limit))).IsEqualTo("n: 1000");
        _ = await ChannelReader.RunAsync(channel, ServerSql.Keep(adapter, "copied", ServerSql.Numbers, "i", "FROM n"), new(Limit));
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT count(*) AS n FROM copied")).IsEqualTo("n: 1000");
        await Assert.That(await ChannelReader.CountAsync(channel, "SELECT i FROM copied", 0)).IsEqualTo("1000");
    }

    /// <summary>An open transaction survives a query that stops at the limit.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task LimitKeepsTransaction(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Setup}; BEGIN; INSERT INTO items VALUES (2, 'two')"));
        await Assert.That(await ChannelReader.CountAsync(channel, ServerSql.For(adapter, Endless), Limit)).IsEqualTo("11");
        _ = await ChannelReader.RunAsync(channel, "COMMIT");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("2");
    }

    /// <summary>Canceling stops the source itself, and the connection keeps its state.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task CancelsRunningQuery(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Setup}; CREATE TEMPORARY TABLE scratch(t INTEGER); BEGIN; INSERT INTO items VALUES (2, 'two')"));
        foreach (var sql in new[] { Slow, Endless })
        {
            using var canceling = new CancellationTokenSource(Moment);
            var started = Stopwatch.GetTimestamp();
            await Assert.That(() => ReadAsync(channel, ServerSql.For(adapter, sql), canceling.Token)).Throws<OperationCanceledException>();
            await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(Soon);
        }

        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"SELECT count(*) AS n FROM scratch; {Count}"))).IsEqualTo("n: 0\nn: 2");
    }

    /// <summary>Canceling also ends the wait for a lock.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task CancelsLockWait(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var holder = scope.Session.OpenChannel();
        await using var waiting = scope.Session.OpenChannel();
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        _ = await ChannelReader.RunAsync(holder, ServerSql.For(adapter, "BEGIN; UPDATE items SET name = 'x'"));
        using var canceling = new CancellationTokenSource(Moment);
        var started = Stopwatch.GetTimestamp();
        await Assert.That(() => ReadAsync(waiting, "UPDATE items SET name = 'y'", canceling.Token)).Throws<OperationCanceledException>();
        await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(Soon);
        _ = await ChannelReader.RunAsync(holder, "COMMIT");
        await Assert.That(await ChannelReader.RunAsync(waiting, "UPDATE items SET name = 'y' WHERE name = 'x'")).IsEqualTo(Affected);
    }

    /// <summary>A canceled token is honored before anything runs, and closing a busy editor stops it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ClosingStopsRunningScript(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        var channel = scope.Session.OpenChannel();
        await Assert.That(() => ChannelReader.RunAsync(channel, Setup, null, new(true))).Throws<OperationCanceledException>();
        _ = await ChannelReader.RunAsync(channel, Setup);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Task.Run(() =>
        {
            started.SetResult();
            return ReadAsync(channel, ServerSql.For(adapter, Slow), CancellationToken.None);
        });
        await started.Task;
        using var timer = new PeriodicTimer(Moment);
        _ = await timer.WaitForNextTickAsync();
        await Assert.That(() => ChannelReader.RunAsync(channel, Count)).Throws<InvalidOperationException>();
        await channel.DisposeAsync();
        await Assert.That(async () => await running.WaitAsync(TimeSpan.FromMinutes(1))).Throws<OperationCanceledException>();
    }

    /// <summary>Named values reach every statement, whatever their type.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task BindsParameters(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        var values = new ExecutionOptions(0, new Dictionary<string, object?> { ["@id"] = Second, ["name"] = "it's", ["none"] = null, ["text"] = "2" });
        const string script = "INSERT INTO items VALUES (@id, @name), (3, @none); SELECT name FROM items WHERE id = @text; SELECT count(*) AS n FROM items WHERE name = @name";
        await Assert.That(await ChannelReader.RunAsync(channel, script, values)).IsEqualTo("affected 2\nname: it's\nn: 1");
    }

    /// <summary>A failure ends the script, keeps the connection and reports the statements before it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportsFailures(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Setup}; CREATE TEMPORARY TABLE scratch(t INTEGER)"));
        foreach (var sql in new[] { "SELECT * FROM items; INSERT INTO items VALUES (1, 'again')", "SELECT * FROM missing", "SELECT 1 AS a; SELECT * FROM missing", "SELEC 1" })
        {
            await Assert.That(() => ChannelReader.RunAsync(channel, sql)).Throws<DbException>();
        }

        await Assert.That(await ChannelReader.RunAsync(channel, ServerSql.For(adapter, $"{Count}; SELECT count(*) AS n FROM scratch"))).IsEqualTo("n: 1\nn: 0");
        await Assert.That(channel.InTransaction).IsFalse();
    }

    /// <summary>Reads every row without keeping it.</summary>
    /// <param name="channel">Open channel.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    private static async Task ReadAsync(IQueryChannel channel, string sql, CancellationToken cancellationToken)
    {
        await foreach (var outcome in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken))
        {
            if (outcome.Rows is null)
            {
                continue;
            }

            await foreach (var row in outcome.Rows.Rows)
            {
                _ = row;
            }
        }
    }
}
