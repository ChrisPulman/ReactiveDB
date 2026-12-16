// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises standalone SQL index declarations and their effects.</summary>
public sealed class SqlIndexTests
{
    /// <summary>Shared index statement.</summary>
    private const string CreatePair = "CREATE UNIQUE INDEX ix_pair ON items (a, b)";

    /// <summary>Shared index statement.</summary>
    private const string DropPair = "DROP INDEX ix_pair";

    /// <summary>Shared index statement.</summary>
    private const string CreateSingle = "CREATE INDEX ix_a ON items (a)";

    /// <summary>Updated amount.</summary>
    private const int Updated = 20;

    /// <summary>Third row identifier.</summary>
    private const int Three = 3;

    /// <summary>Second row identifier.</summary>
    private const int Two = 2;

    /// <summary>Creates and drops indexes with conditional clauses and catalog-wide names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndexNamesAndConditionalClauses()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE first_items (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE second_items (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync("CREATE INDEX ix_pair ON first_items (a, b)", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("CREATE INDEX IF NOT EXISTS ix_pair ON second_items (a, b)", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE INDEX IX_PAIR ON second_items (a, b)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await db.ExecuteSqlAsync(DropPair, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync(DropPair, CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(await db.ExecuteSqlAsync("DROP INDEX IF EXISTS ix_pair", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("CREATE UNIQUE INDEX ix_pair ON second_items (a, b)", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>A failed unique build leaves the catalog unchanged and can be retried after correcting rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedUniqueBuildCanBeRetried()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 1), (2, 1, 1)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(CreatePair, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("UPDATE items SET b = 2 WHERE id = 2", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync(CreatePair, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (3, 1, 2)", CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql("SELECT id FROM items WHERE a = 1 AND b = 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
    }

    /// <summary>Unique indexes permit null components and support explicit conflict targets.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UniqueIndexConflictTargetsAndNulls()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER, value INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreatePair, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 1, 10), (2, NULL, 1, 10), (3, NULL, 1, 10), (4, 1, NULL, 10), (5, 1, NULL, 10)", CancellationToken.None);
        var affected = await db.ExecuteSqlAsync("INSERT INTO items VALUES (6, 1, 1, 20) ON CONFLICT (b, a) DO UPDATE SET value = excluded.value", CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT value FROM items WHERE a = 1 AND b = 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["value"]).IsEqualTo(Updated);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (6, 1, 2, 10) ON CONFLICT (a) DO NOTHING", CancellationToken.None)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync(DropPair, CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (6, 1, 1, 10) ON CONFLICT (a, b) DO NOTHING", CancellationToken.None)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (6, 1, 1, 10)", CancellationToken.None);
    }

    /// <summary>Snapshot queries retain old rows while indexed values are updated and deleted.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SnapshotAndMutations()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 1), (2, 2, 2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE INDEX ix_pair ON items (a, b)", CancellationToken.None);
        var before = db.Current;
        _ = await db.ExecuteSqlAsync("UPDATE items SET a = 3 WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (3, 2, 2)", CancellationToken.None);
        var oldRows = await before.QuerySql("SELECT id FROM items WHERE a = 1 AND b = 1", CancellationToken.None).ToArrayAsync();
        var newRows = await db.Current.QuerySql("SELECT id FROM items WHERE a = 3 AND b = 1", CancellationToken.None).ToArrayAsync();
        var replacedRows = await db.Current.QuerySql("SELECT id FROM items WHERE a = 2 AND b = 2", CancellationToken.None).ToArrayAsync();
        await Assert.That(oldRows.Length).IsEqualTo(1);
        await Assert.That(oldRows[0]["id"]).IsEqualTo(1);
        await Assert.That(newRows.Length).IsEqualTo(1);
        await Assert.That(newRows[0]["id"]).IsEqualTo(1);
        await Assert.That(replacedRows.Length).IsEqualTo(1);
        await Assert.That(replacedRows[0]["id"]).IsEqualTo(Three);
    }

    /// <summary>Dropping or replacing a table releases names of its standalone indexes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TableRemovalReleasesIndexName()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateSingle, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DROP TABLE items", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER)", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync(CreateSingle, CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE TABLE items (id INTEGER PRIMARY KEY, a INTEGER)", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync(CreateSingle, CancellationToken.None)).IsEqualTo(0L);
    }
}
