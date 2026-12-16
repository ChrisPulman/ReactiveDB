// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL table creation and its automatically bound columns.</summary>
public sealed class SqlCreateTests
{
    /// <summary>Expected number of rows in the multirow tests.</summary>
    private const int Two = 2;

    /// <summary>Text value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Table shared by creation mode tests.</summary>
    private const string CreateItems = "CREATE TABLE items (id INTEGER)";

    /// <summary>Creates a table, inserts values, and queries its bound columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CreatesWritableTable()
    {
        var db = new Database();
        var created = await db.ExecuteSqlAsync("CREATE TABLE people (id INTEGER PRIMARY KEY, name TEXT NOT NULL)", CancellationToken.None);
        await Assert.That(created).IsEqualTo(0L);
        var inserted = await db.ExecuteSqlAsync("INSERT INTO people (name, id) VALUES ('Ada', 1), ('Grace', 2)", CancellationToken.None);
        await Assert.That(inserted).IsEqualTo((long)Two);
        var rows = await db.Current.QuerySql("SELECT id, name FROM people ORDER BY id", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("Ada");
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["name"]).IsEqualTo("Grace");
    }

    /// <summary>Enforces all components of a composite primary key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositePrimaryKeyRejectsDuplicate()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE pairs (a INTEGER, b INTEGER, value TEXT, PRIMARY KEY (a, b))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO pairs VALUES (1, 1, 'first'), (1, 2, 'second')", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO pairs VALUES (1, 1, 'duplicate')", CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql("SELECT a, b, value FROM pairs ORDER BY b", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("first");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("second");
    }

    /// <summary>Rejects null in a required column on both inserts and updates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NotNullRejectsInvalidWrites()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE people (id INTEGER PRIMARY KEY, name TEXT NOT NULL)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO people VALUES (1, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("INSERT INTO people VALUES (1, 'Ada')", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE people SET name = NULL WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql("SELECT name FROM people", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("Ada");
    }

    /// <summary>Allows and updates identical rows when no primary key was declared.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task KeylessTablePreservesDuplicateRows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE notes (value TEXT)", CancellationToken.None);
        var inserted = await db.ExecuteSqlAsync("INSERT INTO notes VALUES ('same'), ('same')", CancellationToken.None);
        await Assert.That(inserted).IsEqualTo((long)Two);
        var updated = await db.ExecuteSqlAsync("UPDATE notes SET value = 'changed' WHERE value = 'same'", CancellationToken.None);
        await Assert.That(updated).IsEqualTo((long)Two);
        var rows = await db.Current.QuerySql("SELECT value FROM notes", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("changed");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("changed");
    }

    /// <summary>Preserves an existing table with IF NOT EXISTS and replaces it with OR REPLACE.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CreateModesPreserveOrReplaceTable()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        var ignored = await db.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS items (name TEXT)", CancellationToken.None);
        await Assert.That(ignored).IsEqualTo(0L);
        var original = await db.Current.QuerySql("SELECT id FROM items", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(original.Length).IsEqualTo(1);
        await Assert.That(original[0]["id"]).IsEqualTo(1);
        var replaced = await db.ExecuteSqlAsync("CREATE OR REPLACE TABLE items (name TEXT)", CancellationToken.None);
        await Assert.That(replaced).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES ('new')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT name FROM items", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("new");
    }

    /// <summary>Dropping a missing table with IF EXISTS succeeds repeatedly.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DropIfExists()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync("DROP TABLE IF EXISTS items", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("DROP TABLE IF EXISTS items", CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (name TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES ('fresh')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT name FROM items", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("fresh");
    }

    /// <summary>Creates a table only when the command signal is subscribed.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CreateSignalIsCold()
    {
        var db = new Database();
        var before = db.Current;
        var signal = db.ExecuteSqlSignal(CreateItems);
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var result = await signal.CollectArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(result[0]).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM items", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
    }
}
