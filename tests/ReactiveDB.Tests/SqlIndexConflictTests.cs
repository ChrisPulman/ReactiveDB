// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises conflict resolution against unique keys and the primary index.</summary>
public sealed class SqlIndexConflictTests
{
    /// <summary>Two matching records.</summary>
    private const int Two = 2;

    /// <summary>Three accepted rows.</summary>
    private const int Three = 3;

    /// <summary>Invalid or ambiguous constraint declaration.</summary>
    /// <param name="sql">Statement to reject.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CREATE TABLE rejected (CHECK (1 = 1))")]
    [Arguments("CREATE TABLE rejected (id INT UNIQUE UNIQUE)")]
    [Arguments("CREATE TABLE rejected (id INT, UNIQUE (ID, id))")]
    [Arguments("CREATE TABLE rejected (id INT, UNIQUE (other))")]
    [Arguments("CREATE TABLE rejected (id INT, CHECK (id > 0) extra)")]
    [Arguments("CREATE TABLE rejected (id INT, CHECK (unknown_col = 1))")]
    [Arguments("CREATE TABLE rejected (id INT CHECK ((id > 0))")]
    public async Task InvalidConstraints(string sql)
    {
        var db = new Database();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>A skipped input cannot reserve a different unique key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IgnoreAllConflicts()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT PRIMARY KEY, code TEXT UNIQUE, serial INT UNIQUE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'a', 1)", CancellationToken.None);
        var rows = await db.ExecuteReturningAsync(
            "INSERT OR IGNORE INTO t VALUES (1, 'b', 2), (2, 'b', 1), (2, 'b', 2), (2, 'c', 3), (3, 'b', 3), (3, 'c', 3), (4, NULL, NULL) RETURNING id",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["id"]).IsEqualTo(Three);
        var count = await db.ExecuteSqlAsync("INSERT INTO t VALUES (5, NULL, NULL), (6, 'b', 9) ON CONFLICT DO NOTHING", CancellationToken.None);
        await Assert.That(count).IsEqualTo(1L);
    }

    /// <summary>A target selects the stored owner, while other constraints still apply.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TargetedUpdates()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT PRIMARY KEY, region TEXT, code INT, n INT CHECK(n >= 0), UNIQUE (region, code))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'a', 1, 1), (2, 'b', 1, 2)", CancellationToken.None);
        var rows = await db.ExecuteReturningAsync(
            "INSERT INTO t VALUES (8, 'a', 1, 2), (9, 'a', 1, 4), (3, 'c', 2, 1), (4, NULL, 1, 1) "
            + "ON CONFLICT (code, REGION) DO UPDATE SET n = n + excluded.n RETURNING id, n",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(Three);
        await Assert.That(await db.ExecuteSqlAsync("INSERT INTO t VALUES (7,'a',1,1) ON CONFLICT (region,code) DO NOTHING", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,'d',1,1) ON CONFLICT (id) DO UPDATE SET n = 1", CancellationToken.None)).IsEqualTo(1L);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,'d',1,1) ON CONFLICT (region,code) DO UPDATE SET n = 3", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (9,'a',1,1) ON CONFLICT (id) DO NOTHING", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (9,'a',1,1) ON CONFLICT DO UPDATE SET n = 1", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Handles a single unique constraint when no explicit primary key exists.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ImplicitUnique()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (name TEXT UNIQUE, qty INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES ('x', 1)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES ('x', 2) ON CONFLICT DO UPDATE SET qty = qty + excluded.qty", CancellationToken.None);
        var updated = await db.Current.QuerySql("SELECT qty FROM items", CancellationToken.None).SingleAsync();
        await Assert.That(updated["qty"]).IsEqualTo(Three);
        _ = await db.ExecuteSqlAsync("INSERT OR REPLACE INTO items VALUES ('x', 2)", CancellationToken.None);
        var replaced = await db.Current.QuerySql("SELECT qty FROM items", CancellationToken.None).SingleAsync();
        await Assert.That(replaced["qty"]).IsEqualTo(Two);
        await Assert.That(await db.ExecuteSqlAsync("INSERT OR IGNORE INTO items VALUES ('x', 3)", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("INSERT INTO items VALUES ('y', 1) ON CONFLICT (name) DO NOTHING", CancellationToken.None)).IsEqualTo(1L);
    }

    /// <summary>Two independent unique keys require an explicit update target.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AmbiguousUnique()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (name TEXT UNIQUE, sku TEXT UNIQUE)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES ('x','y') ON CONFLICT DO UPDATE SET sku = 'z'", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES ('x','y') ON CONFLICT (bad) DO NOTHING", CancellationToken.None)).Throws<FormatException>();
    }
}
