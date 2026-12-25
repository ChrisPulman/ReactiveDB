// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks scripts that relational sessions run for tools.</summary>
public sealed class ProviderSessionTests
{
    /// <summary>Creates a table with one row.</summary>
    private const string Setup = "CREATE TABLE items(id INTEGER PRIMARY KEY, name VARCHAR(20)); INSERT INTO items VALUES (1, 'one')";

    /// <summary>Violates the key of the first row.</summary>
    private const string Duplicate = "INSERT INTO items VALUES (1, 'again')";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) AS n FROM items";

    /// <summary>Reads the name of the first row.</summary>
    private const string Name = "SELECT name FROM items";

    /// <summary>Another name.</summary>
    private const string Changed = "changed";

    /// <summary>A read that ends after its source was closed leaves no file open, so that Windows can delete it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateReadsLeaveNoFileOpen()
    {
        using var directory = new TemporaryDirectory();
        var session = (ProviderSession)await SourceFactory.OpenSqliteAsync(directory.File("late.db"), true, CancellationToken.None);
        _ = await SessionReader.TextAsync(session, Setup);
        await session.DisposeAsync();
        await foreach (var row in session.RowsAsync(Count, null, CancellationToken.None))
        {
            await Assert.That(row[0]).IsEqualTo(1L);
        }
    }

    /// <summary>The error of a statement after a query is reported.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportsLaterErrors(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(() => SessionReader.TextAsync(scope.Session, $"SELECT * FROM items; {Duplicate}")).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>Rows of a query after a change are returned.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReturnsRowsAfterChange(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(await SessionReader.TextAsync(scope.Session, "INSERT INTO items VALUES (2, 'two'); SELECT id, name FROM items ORDER BY id")).IsEqualTo("1|one;2|two");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT 1; UPDATE items SET name = 'x'")).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "UPDATE items SET name = 'y'")).IsEqualTo("affected 2");
    }

    /// <summary>Maintenance statements of MySQL return a table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsMaintenanceRows()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        _ = await SessionReader.TextAsync(scope.Session, Setup);
        foreach (var statement in new[] { "CHECK", "ANALYZE", "OPTIMIZE" })
        {
            await Assert.That(await SessionReader.TextAsync(scope.Session, $"{statement} TABLE items")).Contains($"{scope.Schema}.items|{statement.ToLowerInvariant()}|status|OK");
        }
    }

    /// <summary>A result without rows still has its column names.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task NamesColumnsOfEmptyResult(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        var result = await scope.Session.ExecuteAsync("SELECT id, name FROM items WHERE id = 5", CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(result.Rows!.Rows)).IsEmpty();
        await Assert.That(string.Join(',', result.Rows.Columns.Current)).IsEqualTo("id,name");
    }

    /// <summary>Long results arrive completely, whether or not other statements surround them.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReadsLongResults(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        var pairs = ServerSql.Keep(adapter, "pairs", ServerSql.Numbers, "a.i AS i, b.i AS j", "FROM n AS a, n AS b WHERE a.i <= 200 AND b.i <= 200");
        _ = await SessionReader.TextAsync(scope.Session, $"{Setup}; {pairs}");
        const string counted = "SELECT count(*) AS n FROM pairs";
        foreach (var script in new[] { "SELECT * FROM pairs", "SELECT * FROM pairs; UPDATE items SET name = 'x'", "SELECT 1; SELECT * FROM pairs" })
        {
            var result = await scope.Session.ExecuteAsync(script, CancellationToken.None);
            var count = 0;
            await foreach (var row in result.Rows!.Rows)
            {
                count += row.Length;
            }

            await Assert.That($"{count / result.Rows.Columns.Current.Length}").IsEqualTo(await SessionReader.TextAsync(scope.Session, counted));
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, Name)).IsEqualTo("x");
        await Assert.That(() => SessionReader.TextAsync(scope.Session, $"SELECT * FROM pairs; UPDATE items SET name = 'y'; {Count}")).Throws<InvalidOperationException>();
    }

    /// <summary>A tool script cannot leave its transaction open, because nobody could end it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportsOpenTransaction(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(() => SessionReader.TextAsync(scope.Session, ServerSql.For(adapter, "BEGIN; DELETE FROM items"))).Throws<InvalidOperationException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>Catalog queries return named rows with bound values, and stopping early leaves the connection usable.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task QueriesNamedRows(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        var values = new Dictionary<string, object?> { ["@id"] = 1, ["name"] = "one", ["none"] = null };
        var sql = $"SELECT id AS {scope.Dialect.Quote("Key")}, name FROM items WHERE id = @id AND name = @name AND coalesce(@none, 'x') = 'x'";
        await foreach (var row in scope.Session.QueryAsync(sql, values, CancellationToken.None))
        {
            await Assert.That($"{row["key"]} {row["NAME"]}").IsEqualTo("1 one");
        }

        await using (var rows = scope.Session.RowsAsync("SELECT id FROM items UNION ALL SELECT 2 UNION ALL SELECT 3", null, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>Several changes are applied together or not at all.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task AppliesChangesTogether(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        var values = new Dictionary<string, object?> { ["id"] = 1L, ["name"] = Changed };
        const string update = "UPDATE items SET name = @name WHERE id = @id";
        await Assert.That(async () => await scope.Session.TransactionAsync(FailAsync, CancellationToken.None)).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Name)).IsEqualTo("one");
        await scope.Session.TransactionAsync(WorkAsync, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(scope.Session, Name)).IsEqualTo(Changed);

        async ValueTask FailAsync(ProviderTransaction transaction, CancellationToken token)
        {
            _ = await transaction.ExecuteAsync(update, values, token);
            _ = await transaction.ExecuteAsync(Duplicate, null, token);
        }

        async ValueTask WorkAsync(ProviderTransaction transaction, CancellationToken token)
        {
            _ = await transaction.ExecuteAsync(update, values, token);

            // A row that already has the values still counts, so that an editor can tell it from a missing row.
            await Assert.That(await transaction.ExecuteAsync(update, values, token)).IsEqualTo(1);
            await foreach (var row in transaction.QueryAsync(Name, null, token))
            {
                await Assert.That(row["name"]).IsEqualTo(Changed);
            }

            await foreach (var row in transaction.RowsAsync(Count, null, token))
            {
                await Assert.That(CellText.Format(row[0])).IsEqualTo("1");
            }
        }
    }

    /// <summary>A read-only connection reads and refuses every kind of change.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReadOnlyRefusesChanges(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await using var reading = await scope.AnotherAsync(scope.Details with { IsReadOnly = true });
        await Assert.That(reading.CanImport).IsFalse();
        await Assert.That(await SessionReader.TextAsync(reading, Name)).IsEqualTo("one");
        await using var channel = reading.OpenChannel();
        foreach (var sql in new[] { "DELETE FROM items", "SELECT 1; INSERT INTO items VALUES (2, 'two')", "CREATE TABLE other(n INTEGER)", "WITH a AS (SELECT 1) DELETE FROM items" })
        {
            await Assert.That(() => ChannelReader.RunAsync(channel, sql)).Throws<Exception>();
        }

        await Assert.That(async () => await reading.TransactionAsync(static (_, _) => ValueTask.CompletedTask, CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = StoreRows.Shape("id", "1", typeof(int));
        await Assert.That(async () => await reading.ImportAsync("other", rows, new Progress<long>(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>The server itself refuses changes that the application cannot recognize.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task ServerRefusesHiddenChanges(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var function = adapter switch
        {
            Servers.PostgreSql => "CREATE FUNCTION f() RETURNS INTEGER LANGUAGE sql AS 'DELETE FROM items; SELECT 1'",
            Servers.SqlServer => "CREATE FUNCTION f(@id integer) RETURNS integer AS BEGIN DECLARE @sql nvarchar(50) = N'DELETE FROM items'; EXEC sp_executesql @sql; RETURN 1; END",
            _ => "CREATE FUNCTION f() RETURNS INTEGER BEGIN DELETE FROM items; RETURN 1; END",
        };
        var call = adapter is Servers.SqlServer ? "SELECT dbo.f(1) AS n" : "SELECT f()";
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        _ = await SessionReader.TextAsync(scope.Session, function);
        await using var reading = await scope.AnotherAsync(scope.Details with { IsReadOnly = true });
        await using var channel = reading.OpenChannel();
        await Assert.That(() => ChannelReader.RunAsync(channel, call)).Throws<DbException>();
        await Assert.That(() => SessionReader.TextAsync(reading, call)).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>The session knows its server and lists the databases on it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task DescribesServer(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await Assert.That(scope.Session.Version).IsNotEmpty();
        await Assert.That(scope.Session.Provider).IsEqualTo(scope.Dialect);
        var names = await scope.Session.DatabasesAsync(CancellationToken.None);
        if (adapter is Servers.Sqlite)
        {
            await Assert.That(names).IsEmpty();
            return;
        }

        await Assert.That(names).Contains(adapter is Servers.MySql ? scope.Schema : scope.Details.Database);
        await Assert.That(scope.Session.IsMariaDb).IsEqualTo(scope.Session.Version.Contains("MariaDB", StringComparison.Ordinal));
    }

    /// <summary>A statement that reaches the time limit of the connection says so.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task ExplainsTimeLimit(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        await using var limited = await scope.AnotherAsync(scope.Details with { CommandSeconds = 1 });
        await using var channel = limited.OpenChannel();
        var sleep = adapter switch
        {
            Servers.PostgreSql => "SELECT pg_sleep(20)",
            Servers.SqlServer => "WAITFOR DELAY '0:00:20'",
            _ => "SELECT sleep(20) + 1 AS n",
        };
        await Assert.That(() => ChannelReader.RunAsync(channel, sleep)).Throws<TimeoutException>();
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT 1 AS a")).IsEqualTo("a: 1");
    }

    /// <summary>A script that fails inside its transaction leaves nothing locked and nothing changed.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task FailedScriptReleasesTransaction(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(() => SessionReader.TextAsync(scope.Session, ServerSql.For(adapter, $"BEGIN; INSERT INTO items VALUES (2, 'two'); {Duplicate}"))).Throws<DbException>();
        await using var other = await scope.AnotherAsync();
        await Assert.That(await SessionReader.TextAsync(other, "INSERT INTO items VALUES (3, 'three')")).IsEqualTo("affected 1");
        await Assert.That(await SessionReader.TextAsync(scope.Session, ServerSql.For(adapter, $"BEGIN; INSERT INTO items VALUES (4, 'four'); COMMIT; {Count}"))).IsEqualTo("3");
    }
}
