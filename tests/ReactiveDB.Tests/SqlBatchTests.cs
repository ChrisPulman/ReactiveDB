// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Exercises atomic SQL scripts.</summary>
public sealed class SqlBatchTests
{
    /// <summary>Commits data and handles quotes and comments.</summary>
    /// <param name="opener">The transaction opener.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("BEGIN TRANSACTION")]
    [Arguments("sTaRt/* comment; */\t-- line comment;\r\n\tTrAnSaCtIoN")]
    [Arguments("BEGIN \t/* comment */ TRANSACTION")]
    [Arguments("BEGIN /* outer /* hidden; ABORT */ tail */ TRANSACTION")]
    public async Task Commit(string opener)
    {
        var db = new Database();
        var script = $"""
            /* start */{opener}; CREATE TABLE items (id BIGINT PRIMARY KEY, name TEXT); -- comment;
            INSERT INTO items VALUES (1, 'a;''b'); cOmMiT /* end */;
            """;
        var affected = await db.ExecuteBatchAsync(script, CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT name FROM items", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["name"]).IsEqualTo("a;'b");
        await Assert.That(db.Current.Version).IsEqualTo(1L);
        await Assert.That(await db.ExecuteBatchAsync("; -- eof", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteBatchAsync("BEGIN;COMMIT", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Discards staged writes without publishing a new snapshot when aborting.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Abort()
    {
        var db = new Database();
        await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT); INSERT INTO items VALUES (1)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(await db.ExecuteBatchAsync("BEGIN; INSERT INTO items VALUES (2); aBoRt/**/;", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(ReferenceEquals(before, db.Current)).IsTrue();
    }

    /// <summary>Rejects invalid transaction control without publishing any staged DDL.</summary>
    /// <param name="sql">The malformed script.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("START")]
    [Arguments("BEGIN TRANSACTION extra; COMMIT")]
    [Arguments("START TRANSACTION extra; COMMIT")]
    [Arguments("START TRANSACTION; CREATE TABLE items (id BIGINT)")]
    [Arguments("START TRANSACTION; CREATE TABLE items (id BIGINT); BEGIN; COMMIT")]
    [Arguments("BEGIN; CREATE TABLE items (id BIGINT); START TRANSACTION; ABORT")]
    [Arguments("BEGIN; CREATE TABLE items (id BIGINT); COMMIT extra")]
    [Arguments("BEGIN; CREATE TABLE items (id BIGINT); ABORT()")]
    [Arguments("BEGIN; ABORT; CREATE TABLE items (id BIGINT)")]
    [Arguments("CREATE TABLE items (id BIGINT); ABORT")]
    [Arguments("CREATE TABLE items (id BIGINT); START TRANSACTION; COMMIT")]
    [Arguments("SAVEPOINT s")]
    [Arguments("BEGIN; SAVEPOINT; COMMIT")]
    [Arguments("BEGIN; SAVEPOINT SAVEPOINT s; COMMIT")]
    [Arguments("BEGIN; ROLLBACK TO SAVEPOINT s; COMMIT")]
    [Arguments("BEGIN; SAVEPOINT s; SAVEPOINT child; ROLLBACK TO s; RELEASE SAVEPOINT child; COMMIT")]
    [Arguments("BEGIN; SAVEPOINT s; SAVEPOINT child; RELEASE s; ROLLBACK TO SAVEPOINT child; COMMIT")]
    public async Task InvalidControl(string sql)
    {
        var db = new Database();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteBatchAsync(sql, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(ReferenceEquals(before, db.Current)).IsTrue();
    }

    /// <summary>Restores nested captures, including affected counts and transactional sequence values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Savepoints()
    {
        const string script = """
            CREATE SEQUENCE ids;
            CREATE TABLE items (id BIGINT PRIMARY KEY, qty BIGINT DEFAULT nextval('ids'));
            """;
        var db = new Database();
        await db.ExecuteBatchAsync(script, CancellationToken.None);
        var before = db.Current.Version;
        var count = await db.ExecuteBatchAsync(
            """
            BEGIN;
            INSERT INTO items (id) VALUES (2);
            SAVEPOINT "Outer";
            INSERT INTO items (id) VALUES (3);
            SAVEPOINT inner_scope;
            SAVEPOINT "Outer";
            INSERT INTO items (id) VALUES (9);
            ROLLBACK TO SAVEPOINT "Outer";
            RELEASE SAVEPOINT "Outer";
            ROLLBACK TO SAVEPOINT "outer";
            INSERT INTO items (id) VALUES (5);
            ROLLBACK TO "Outer";
            INSERT INTO items (id) VALUES (4);
            SAVEPOINT child;
            RELEASE "Outer";
            COMMIT;
            """,
            CancellationToken.None);
        const long two = 2L;
        const long four = 4L;
        var rows = await db.Current.QuerySql("SELECT id, qty FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(count).IsEqualTo(two);
        await Assert.That(db.Current.Version).IsEqualTo(before + 1);
        await Assert.That(rows.Length).IsEqualTo((int)two);
        await Assert.That(rows[0]["id"]).IsEqualTo(two);
        await Assert.That(rows[1]["id"]).IsEqualTo(four);
        await Assert.That(rows[0]["qty"]).IsEqualTo(1L);
        await Assert.That(rows[1]["qty"]).IsEqualTo(two);
    }

    /// <summary>Persists only surviving rows, catalog objects and indexes after a savepoint rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SavepointJournal()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-savepoint-");
        var path = Path.Combine(directory.FullName, "database.dbrx");
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await db.ExecuteBatchAsync(
                    "CREATE TABLE items (id BIGINT PRIMARY KEY, qty BIGINT); INSERT INTO items VALUES (1,10)",
                    CancellationToken.None);
                _ = await db.ExecuteBatchAsync(
                    """
                    BEGIN;
                    CREATE INDEX live ON items(qty);
                    CREATE VIEW stock AS SELECT * FROM items;
                    UPDATE items SET qty=11 WHERE id=1;
                    SAVEPOINT s;
                    DROP INDEX live;
                    DROP VIEW stock;
                    CREATE TABLE transient (id BIGINT);
                    INSERT INTO items VALUES (2,20);
                    ROLLBACK TO s;
                    INSERT INTO items VALUES (3,30);
                    COMMIT;
                    """,
                    CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var retained = await reopened.Current.QuerySql("SELECT id FROM stock WHERE qty=11", CancellationToken.None).SingleAsync();
            await Assert.That(retained["id"]).IsEqualTo(1L);
            var rows = await reopened.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
            const long three = 3L;
            const int survivingRows = 2;
            await Assert.That(rows.Length).IsEqualTo(survivingRows);
            await Assert.That(rows[0]["id"]).IsEqualTo(1L);
            await Assert.That(rows[1]["id"]).IsEqualTo(three);
            await Assert.That(async () => await reopened.Current.QuerySql("SELECT * FROM transient", CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Discards DDL on explicit rollback or errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RollbackAndFailure()
    {
        var db = new Database();
        await Assert.That(await db.ExecuteBatchAsync("BEGIN; CREATE TABLE items (id BIGINT); ROLLBACK", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(db.Current.Version).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT); INVALID", CancellationToken.None)).Throws<Exception>();
        await Assert.That(db.Current.Version).IsEqualTo(0L);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT)", cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects malformed scripts before publication.</summary>
    /// <param name="sql">The malformed script.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("BEGIN")]
    [Arguments("BEGIN;CREATE TABLE items (id BIGINT)")]
    [Arguments("BEGIN;ROLLBACK;COMMIT;COMMIT")]
    [Arguments("'unfinished")]
    [Arguments("/* unfinished")]
    [Arguments("COMMIT")]
    [Arguments("START_TRANSACTION; COMMIT")]
    [Arguments("CREATE TABLE \"a;\"\"b\" (id BIGINT)")]
    public async Task Invalid(string sql)
    {
        var db = new Database();
        await Assert.That(async () => await db.ExecuteBatchAsync(sql, CancellationToken.None)).Throws<Exception>();
        await Assert.That(db.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Guards null arguments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Nulls()
    {
        await Assert.That(static async () => await ((Database)null!).ExecuteBatchAsync(string.Empty, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await ((DatabaseFile)null!).ExecuteBatchAsync(string.Empty, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await new Database().ExecuteBatchAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Persists committed scripts and discards rollbacks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task File()
    {
        var path = Path.Combine(Path.GetTempPath(), $"batch-{Guid.NewGuid():N}.dbrx");
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await db.ExecuteBatchAsync("START TRANSACTION; CREATE TABLE items (id BIGINT); INSERT INTO items VALUES (1); COMMIT", CancellationToken.None)).IsEqualTo(1L);
                await Assert.That(db.Current.Version).IsEqualTo(1L);
                await Assert.That(await db.ExecuteBatchAsync("START TRANSACTION; INSERT INTO items VALUES (2); ABORT", CancellationToken.None)).IsEqualTo(0L);
                await Assert.That(db.Current.Version).IsEqualTo(1L);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await reopened.Current.QuerySql("SELECT * FROM items", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["id"]).IsEqualTo(1L);
            await Assert.That(reopened.Current.Version).IsEqualTo(1L);
        }
        finally
        {
            System.IO.File.Delete(path);
            System.IO.File.Delete($"{path}.wal");
        }
    }
}
