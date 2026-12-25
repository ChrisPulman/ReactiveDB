// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks the lists, checks and copies of SQLite files.</summary>
public sealed class SqliteReportsTests
{
    /// <summary>Rows of the example table.</summary>
    private const long Rows = 2;

    /// <summary>Name of a backup.</summary>
    private const string Copy = "copy.db";

    /// <summary>Contents of a file of the user.</summary>
    private const string Notes = "notes";

    /// <summary>Time until work is canceled.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(200);

    /// <summary>Tables are counted, plans tell which columns have an index, and the storage is described.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileIsDescribed()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        var session = scope.Session;
        const string script = """
            CREATE TABLE small (x); CREATE TABLE t (id INTEGER PRIMARY KEY, a INT, "odd name" TEXT); CREATE INDEX ix ON t (a);
            INSERT INTO t VALUES (1, 2, 'x'), (2, 3, 'y');
            """;
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        var tables = await SqliteReports.TablesAsync(session, CancellationToken.None);
        await Assert.That(tables.Row(0).Text(AdminNames.Table)).IsEqualTo("t");
        await Assert.That(tables.Row(0).Whole(AdminNames.Rows)).IsEqualTo(Rows);
        await Assert.That(tables.Row(0).Text("Columns")).IsEqualTo("3");
        var plans = await SqliteReports.PlansAsync(session, "t", CancellationToken.None);
        await Assert.That(string.Join(' ', Array.ConvertAll(plans.Rows, static row => $"{row[0]}:{row[1]}"))).IsEqualTo("id:True a:True odd name:False");
        var facts = await SqliteReports.StorageAsync(session, CancellationToken.None);
        await Assert.That(facts[0].Value).IsNotEqualTo("0 B");
        await Assert.That(SqliteReports.CheckLog(0)).IsNull();
        await Assert.That(SqliteReports.CheckLog(long.MaxValue)).IsNotNull();
    }

    /// <summary>A copy is complete and checked, and a row without its parent is reported.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopyIsCheckedAndProblemsAreFound()
    {
        using var directory = new TemporaryDirectory();
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        var session = scope.Session;
        const string script = """
            CREATE TABLE p (id INTEGER PRIMARY KEY); CREATE TABLE c (id INTEGER PRIMARY KEY, p INT REFERENCES p);
            INSERT INTO p VALUES (1); INSERT INTO c VALUES (1, 1);
            """;
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        var progress = new Progress<string>();
        await Assert.That(await SqliteReports.CheckAsync(session, progress, CancellationToken.None)).IsEmpty();
        var path = directory.File(Copy);
        await Assert.That(await SqliteReports.BackUpAsync(session, path, true, progress, CancellationToken.None)).IsEmpty();
        await using (var copy = (ProviderSession)await SourceFactory.OpenSqliteAsync(path, false, CancellationToken.None))
        {
            await Assert.That((await SqliteReports.TablesAsync(copy, CancellationToken.None)).Rows.Length).IsEqualTo(1 + 1);
        }

        _ = await session.ExecuteAsync("PRAGMA foreign_keys = OFF; INSERT INTO c VALUES (2, 99), (3, 98)", CancellationToken.None);
        var problems = await SqliteReports.CheckAsync(session, progress, CancellationToken.None);
        await Assert.That(string.Join('|', problems)).IsEqualTo("2 rows of table c without a matching row in p, for example row 2");
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(1);
    }

    /// <summary>Broken references, which the original has as well, do not prevent its backup, and a table without row identity is named without an example.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BrokenReferencesDoNotPreventBackup()
    {
        using var directory = new TemporaryDirectory();
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        const string script = """
            PRAGMA foreign_keys = OFF; CREATE TABLE p (id INTEGER PRIMARY KEY); CREATE TABLE c (code TEXT PRIMARY KEY, p INT REFERENCES p) WITHOUT ROWID; INSERT INTO c VALUES ('x', 9);
            """;
        _ = await scope.Session.ExecuteAsync(script, CancellationToken.None);
        var problems = await SqliteReports.CheckAsync(scope.Session, new Progress<string>(), CancellationToken.None);
        await Assert.That(string.Join('|', problems)).IsEqualTo("1 row of table c without a matching row in p");
        var path = directory.File(Copy);
        var remains = directory.File("copy.db.partial");
        await File.WriteAllTextAsync(remains, Notes);
        var references = await SqliteReports.BackUpAsync(scope.Session, path, true, new Progress<string>(), CancellationToken.None);
        await Assert.That(string.Join('|', references)).IsEqualTo(problems[0]);
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(remains)).IsEqualTo(Notes);
    }

    /// <summary>A backup and a check stop when they are canceled, although SQLite is busy with their statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongWorkIsCanceled()
    {
        using var directory = new TemporaryDirectory();
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        _ = await scope.Session.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)", CancellationToken.None);

        // Another program that writes keeps the statements waiting for much longer than the time until they are canceled.
        await using var other = scope.Session.OpenChannel();
        await foreach (var outcome in other.ExecuteAsync("BEGIN EXCLUSIVE", ExecutionOptions.Everything, CancellationToken.None))
        {
            await Assert.That(outcome.Rows).IsNull();
        }

        using var stop = new CancellationTokenSource(Soon);
        await Assert.That(() => SqliteReports.BackUpAsync(scope.Session, directory.File(Copy), false, new Progress<string>(), stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
        using var next = new CancellationTokenSource(Soon);
        await Assert.That(() => SqliteReports.CheckAsync(scope.Session, new Progress<string>(), next.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>The numbers of tables and indexes agree with their lists, also when a search table has internal tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsAgreeWithLists()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        const string script = """
            CREATE VIRTUAL TABLE words USING fts5(body); CREATE TABLE t (code TEXT PRIMARY KEY, a INT UNIQUE, b INT); CREATE INDEX ix ON t (b); ANALYZE;
            """;
        _ = await scope.Session.ExecuteAsync(script, CancellationToken.None);
        var facts = (await SqliteQueries.All.Server.ReadAsync(scope.Session, CancellationToken.None)).Row(0);
        var tables = await SqliteReports.TablesAsync(scope.Session, CancellationToken.None);
        var indexes = await SqliteQueries.All.Indexes.ReadAsync(scope.Session, CancellationToken.None);
        await Assert.That(tables.Rows.Length).IsEqualTo(1 + 1);
        await Assert.That(facts.Whole("Tables")).IsEqualTo(tables.Rows.Length);
        await Assert.That(string.Join(' ', Array.ConvertAll(indexes.Rows, static row => $"{row[0]}"))).IsEqualTo("t t t");
        await Assert.That(facts.Whole("Indexes")).IsEqualTo(indexes.Rows.Length);
    }
}
