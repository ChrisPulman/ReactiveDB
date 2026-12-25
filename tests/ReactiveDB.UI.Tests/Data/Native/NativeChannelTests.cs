// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks that every editor has its own scope and that each statement reaches the right part of ReactiveDB.</summary>
public sealed class NativeChannelTests
{
    /// <summary>Tables in two schemas with the same name.</summary>
    private const string Setup =
        "CREATE TABLE u (i INTEGER); INSERT INTO u VALUES (100); CREATE SCHEMA k; CREATE TABLE k.u (i INTEGER); INSERT INTO k.u VALUES (1), (2);";

    /// <summary>Query of the table that both schemas have.</summary>
    private const string CountRows = "SELECT count(*) AS n FROM u";

    /// <summary>Selects the second schema.</summary>
    private const string UseSchema = "USE k";

    /// <summary>One changed row.</summary>
    private const string One = "affected 1";

    /// <summary>End of a transaction.</summary>
    private const string Commit = "COMMIT";

    /// <summary>Time after which a long query is canceled, in milliseconds.</summary>
    private const int CancelDelay = 100;

    /// <summary>Largest number of rows kept by a limited editor.</summary>
    private const int Limit = 2;

    /// <summary>Every statement of a script has its own outcome.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsEveryResult()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        var outcome = await ScriptReader.RunAsync(channel, "CREATE TABLE t (a INTEGER); INSERT INTO t VALUES (1), (2); SELECT a FROM t ORDER BY a; SELECT 7 AS x; DELETE FROM t");
        await Assert.That(outcome).IsEqualTo("affected 0 / affected 2 / 1;2 / 7 / affected 2");
    }

    /// <summary>A query without rows still tells the names of its columns, also with parameters and inside a transaction.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Column names.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM t WHERE a < 0", "a,b")]
    [Arguments("SELECT b AS name, count(*) AS n FROM t GROUP BY b", "name,n")]
    [Arguments("WITH x AS (SELECT a FROM t) SELECT a + 1 AS next FROM x ORDER BY a", "next")]
    [Arguments("SELECT a FROM t WHERE a = $a", "a")]
    [Arguments("SELECT a, b FROM t -- nothing", "a,b")]
    public async Task NamesColumnsOfEmptyResults(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE t (a INTEGER, b VARCHAR)");
        await Assert.That(await NamesAsync(channel, sql)).IsEqualTo(expected);
        _ = await ScriptReader.RunAsync(channel, "BEGIN");
        await Assert.That(await NamesAsync(channel, sql)).IsEqualTo(expected);
        await Assert.That(await NamesAsync(channel, "SELECT a FROM t; COMMIT")).IsEqualTo("a");
    }

    /// <summary>USE changes only the editor that runs it, and the explorer keeps reading the whole database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UseIsPrivate()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var first = session.OpenChannel();
        await using var second = session.OpenChannel();
        _ = await ScriptReader.RunAsync(first, Setup);
        await Assert.That(await ScriptReader.MessageAsync(first, UseSchema)).Contains("'k'");
        await Assert.That(await ScriptReader.RunAsync(first, CountRows)).IsEqualTo("2");
        await Assert.That(await ScriptReader.RunAsync(second, CountRows)).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(session, CountRows)).IsEqualTo("1");
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, null)).Keys)).IsEqualTo("main,k");
        _ = await ScriptReader.RunAsync(first, "USE main");
        await Assert.That(await ScriptReader.RunAsync(first, CountRows)).IsEqualTo("1");
        _ = await ScriptReader.RunAsync(first, "SET search_path = 'k'");
        await Assert.That(await ScriptReader.RunAsync(first, CountRows)).IsEqualTo("2");
        await Assert.That(await ScriptReader.RunAsync(second, CountRows)).IsEqualTo("1");
        _ = await ScriptReader.RunAsync(first, "RESET search_path");
        await Assert.That(await ScriptReader.RunAsync(first, CountRows)).IsEqualTo("1");
    }

    /// <summary>Statements that a connection rejects after USE still work and use the selected schema.</summary>
    /// <param name="sql">Script that runs after USE.</param>
    /// <param name="expected">Outcome of its statements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE SEQUENCE s; SELECT nextval('s') AS v; SELECT nextval('s') AS v", "affected 0 / 1 / 2")]
    [Arguments("CREATE TEMP TABLE te AS SELECT * FROM u; INSERT INTO te VALUES (9); SELECT count(*) AS n FROM temp.te", "affected 2 / affected 1 / 3")]
    [Arguments("CREATE INDEX ui ON u (i); SELECT i FROM u WHERE i = 2", "affected 0 / 2")]
    [Arguments("INSERT INTO u WITH x AS (SELECT 5 AS i) SELECT i FROM x; SELECT max(i) AS m FROM u", "affected 1 / 5")]
    [Arguments("CREATE TABLE g AS SELECT * FROM range(3) t(i); SELECT count(*) AS n FROM k.g", "affected 3 / 3")]
    [Arguments("BEGIN; INSERT INTO u VALUES (3); UPDATE u SET i = i + 1; COMMIT; SELECT i FROM k.u ORDER BY i", "affected 0 / affected 1 / affected 3 / affected 0 / 2;3;4")]
    [Arguments("BEGIN; INSERT INTO u VALUES (3); SAVEPOINT p; DELETE FROM u; ROLLBACK TO p; COMMIT; SELECT count(*) AS n FROM k.u", "affected 1 / 3")]
    [Arguments("PREPARE q AS SELECT 5 AS five; EXECUTE q", "affected 0 / 5")]
    [Arguments("-- merge\nANALYZE u; SELECT count(*) AS n FROM u", "affected 0 / 2")]
    [Arguments("INSERT INTO u VALUES (8) RETURNING i; TRUNCATE u; SELECT count(*) AS n FROM k.u", "8 / affected 3 / 0")]
    public async Task RunsEverythingAfterUse(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, Setup);
        _ = await ScriptReader.RunAsync(channel, UseSchema);
        await Assert.That(await ScriptReader.RunAsync(channel, sql)).IsEqualTo(expected);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT i FROM main.u")).IsEqualTo("100");
    }

    /// <summary>Prepared writes, index pragmas and names such as output are not mistaken for queries.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="expected">Outcome of its statements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PREPARE w AS INSERT INTO d VALUES ($1, $2); EXECUTE w(2, 'two'); SELECT count(*) AS n FROM d", "affected 0 / affected 1 / 2")]
    [Arguments("PREPARE w AS DELETE FROM d RETURNING id; EXECUTE w; SELECT count(*) AS n FROM d", "affected 0 / 1 / 0")]
    [Arguments("PRAGMA create_fts_index('d', 'id', 'body'); PRAGMA drop_fts_index('d')", "affected 0 / affected 0")]
    [Arguments("CREATE TABLE output (returning INTEGER); INSERT INTO output VALUES (1); UPDATE output SET returning = 2; SELECT * FROM output", "affected 0 / affected 1 / affected 1 / 2")]
    [Arguments("CREATE SEQUENCE s START 10; INSERT INTO d VALUES (nextval('s'), 'x'); SELECT id FROM d ORDER BY id", "affected 0 / affected 1 / 1;10")]
    public async Task ClassifiesStatements(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE d (id INTEGER PRIMARY KEY, body VARCHAR); INSERT INTO d VALUES (1, 'one')");
        await Assert.That(await ScriptReader.RunAsync(channel, sql)).IsEqualTo(expected);
    }

    /// <summary>Parameters of a prepared statement receive their values from EXECUTE, which can use the parameters of the script.</summary>
    /// <param name="prepared">Statement to prepare.</param>
    /// <param name="expected">Outcome.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id, $1 AS v FROM d WHERE body = $2", "1|5")]
    [Arguments("UPDATE d SET id = $1 WHERE body = $2", "affected 1")]
    public async Task PreparedParametersComeFromTheCall(string prepared, string expected)
    {
        const string call = "EXECUTE q(5, $text)";
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE d (id INTEGER PRIMARY KEY, body VARCHAR); INSERT INTO d VALUES (1, 'one')");
        var options = ExecutionOptions.Everything with { Parameters = new Dictionary<string, object?> { ["text"] = "one" } };
        await Assert.That(await ScriptReader.RunAsync(channel, $"PREPARE q AS {prepared}; {call}", options)).IsEqualTo($"affected 0{ScriptReader.Separator}{expected}");
        _ = await ScriptReader.RunAsync(channel, "UPDATE d SET id = 1; BEGIN");
        await Assert.That(await ScriptReader.RunAsync(channel, call, options)).IsEqualTo(expected);
    }

    /// <summary>A transaction without an end stays open for this editor, holds other writers off and explains itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransactionStaysOpen()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        await using var other = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE t (a INTEGER)");
        await Assert.That(await ScriptReader.MessageAsync(channel, "BEGIN")).Contains(Commit);
        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(await ScriptReader.RunAsync(channel, "INSERT INTO t VALUES (1); SELECT count(*) AS n FROM t")).IsEqualTo("affected 1 / 1");
        await Assert.That(await ScriptReader.RunAsync(other, "SELECT count(*) AS n FROM t")).IsEqualTo("0");
        await Assert.That(() => ScriptReader.RunAsync(other, "INSERT INTO t VALUES (2)")).Throws<InvalidOperationException>().WithMessageContaining("open transaction");
        await Assert.That(() => ScriptReader.RunAsync(channel, "INSERT INTO missing VALUES (2)")).Throws<Exception>();
        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(await ScriptReader.MessageAsync(channel, Commit)).IsEqualTo("Committed.");
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ScriptReader.RunAsync(other, "INSERT INTO t VALUES (2); SELECT count(*) AS n FROM t")).IsEqualTo("affected 1 / 2");
        _ = await ScriptReader.RunAsync(channel, "BEGIN TRANSACTION; DELETE FROM t");
        await Assert.That(await ScriptReader.MessageAsync(channel, "ROLLBACK")).IsEqualTo("Rolled back.");
        await Assert.That(await ScriptReader.RunAsync(other, "SELECT count(*) AS n FROM t")).IsEqualTo("2");
        await Assert.That(() => ScriptReader.RunAsync(channel, Commit)).Throws<InvalidOperationException>();
    }

    /// <summary>A script that fails before its own COMMIT leaves nothing behind, and closing an editor undoes its open transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedTransactionIsUndone()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using (var channel = session.OpenChannel())
        {
            _ = await ScriptReader.RunAsync(channel, "CREATE TABLE t (a INTEGER)");
            await Assert.That(() => ScriptReader.RunAsync(channel, "BEGIN; INSERT INTO t VALUES (1); INSERT INTO missing VALUES (1); COMMIT")).Throws<Exception>();
            await Assert.That(channel.InTransaction).IsFalse();
            _ = await ScriptReader.RunAsync(channel, "BEGIN; INSERT INTO t VALUES (1)");
        }

        await Assert.That(await SessionReader.TextAsync(session, "INSERT INTO t VALUES (5)")).IsEqualTo(One);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT a FROM t")).IsEqualTo("5");
        await Assert.That(() => session.ExecuteAsync("BEGIN; DELETE FROM t", CancellationToken.None).AsTask()).Throws<InvalidOperationException>().WithMessageContaining(Commit);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT a FROM t")).IsEqualTo("5");
    }

    /// <summary>Named and positional parameters work in queries, writes and transactions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindsParameters()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE p (id INTEGER PRIMARY KEY, name VARCHAR)");
        var named = new ExecutionOptions(0, new Dictionary<string, object?> { ["id"] = 1, ["name"] = "it's $id" });
        await Assert.That(await ScriptReader.RunAsync(channel, "INSERT INTO p VALUES ($id, $name); SELECT name FROM p WHERE id = $id", named)).IsEqualTo("affected 1 / it's $id");
        var positional = new ExecutionOptions(0, new Dictionary<string, object?> { ["1"] = Limit, ["2"] = null });
        await Assert.That(await ScriptReader.RunAsync(channel, "INSERT INTO p VALUES (?, ?) RETURNING id, name", positional)).IsEqualTo("2|NULL");
        await Assert.That(await ScriptReader.RunAsync(channel, "BEGIN; UPDATE p SET name = $name WHERE id = 2; SELECT name FROM p WHERE id = 2; COMMIT", named))
            .IsEqualTo("affected 0 / affected 1 / it's $id / affected 0");
        await Assert.That(() => ScriptReader.RunAsync(channel, "SELECT $missing AS x", named)).Throws<ArgumentException>().WithMessageContaining("missing");
    }

    /// <summary>A sorted query is limited to one row more than the editor keeps. Other queries keep their meaning.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Rows returned by the source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM r ORDER BY i DESC -- newest", "9;8;7")]
    [Arguments("SELECT i FROM r ORDER BY i LIMIT 4", "0;1;2;3")]
    [Arguments("SELECT count(*) AS n FROM (SELECT i FROM r ORDER BY i) x", "10")]
    [Arguments("WITH x AS (SELECT i FROM r) SELECT i FROM x ORDER BY i", "0;1;2")]
    [Arguments("SELECT i FROM r WHERE i > 7 UNION ALL SELECT i FROM r WHERE i < 2 ORDER BY i", "0;1;8")]
    public async Task LimitsSortedQueries(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE r AS SELECT * FROM range(10) t(i)");
        await Assert.That(await ScriptReader.RunAsync(channel, sql, new(Limit))).IsEqualTo(expected);
    }

    /// <summary>Queries can read files in the working folder, which can be changed, and combine them with tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFilesInWorkingFolder()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("people.csv"), "id,name\n1,Ann\n2,Bob\n");
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, Setup);
        const string sql = "SELECT name FROM read_csv_auto('people.csv') p JOIN u ON u.i = p.id ORDER BY p.id";
        session.WorkingFolder = null;
        await Assert.That(() => ScriptReader.RunAsync(channel, sql)).Throws<InvalidOperationException>().WithMessageContaining("'Working folder'");
        session.WorkingFolder = directory.Path;
        await Assert.That(await ScriptReader.RunAsync(channel, sql)).IsEqualTo(string.Empty);
        _ = await ScriptReader.RunAsync(channel, UseSchema);
        await Assert.That(await ScriptReader.RunAsync(channel, sql)).IsEqualTo("Ann;Bob");
        await Assert.That(() => ScriptReader.RunAsync(channel, "CREATE TABLE c AS SELECT * FROM read_csv_auto('people.csv')"))
            .Throws<InvalidOperationException>().WithMessageContaining("Save rows as a table");
    }

    /// <summary>Canceling a long query ends it soon and leaves the editor usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsQuery()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        using var canceling = new CancellationTokenSource(TimeSpan.FromMilliseconds(CancelDelay));
        await Assert.That(async () =>
        {
            await foreach (var result in channel.ExecuteAsync("SELECT count(*) AS n FROM range(100000) a, range(100000) b WHERE a.range < b.range", ExecutionOptions.Everything, canceling.Token))
            {
                _ = await SessionReader.TextAsync(result.Rows!.Rows);
            }
        }).Throws<OperationCanceledException>();
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT 1 AS x")).IsEqualTo("1");
    }

    /// <summary>Reads the names of the columns of the first result.</summary>
    /// <param name="channel">Channel.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Names separated by commas.</returns>
    private static async Task<string> NamesAsync(IQueryChannel channel, string sql)
    {
        string? names = null;
        var options = new ExecutionOptions(1, new Dictionary<string, object?> { ["a"] = 1 });
        await foreach (var result in channel.ExecuteAsync(sql, options, CancellationToken.None))
        {
            if (result.Rows is not { } rows)
            {
                continue;
            }

            _ = await rows.Rows.CountAsync();
            names ??= string.Join(',', rows.Columns.Current);
        }

        return names ?? string.Empty;
    }
}
