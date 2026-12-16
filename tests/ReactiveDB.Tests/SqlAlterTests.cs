// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL schema changes on populated tables.</summary>
public sealed class SqlAlterTests
{
    /// <summary>First stored label.</summary>
    private const string FirstLabel = "first";

    /// <summary>Quantity field.</summary>
    private const string Quantity = "quantity";

    /// <summary>Reads converted quantities.</summary>
    private const string SelectQuantity = "SELECT quantity FROM items";

    /// <summary>Key declaration tested against different existing rows.</summary>
    private const string AddKey = "ALTER TABLE items ADD PRIMARY KEY (id)";

    /// <summary>Expected pair size.</summary>
    private const int Pair = 2;

    /// <summary>Quantity before conversion.</summary>
    private const int Initial = 4;

    /// <summary>Default for future rows.</summary>
    private const int DefaultQuantity = 5;

    /// <summary>Converted quantity.</summary>
    private const long Converted = 5L;

    /// <summary>Initial value for existing rows.</summary>
    private const int Backfill = 7;

    /// <summary>Adds and drops columns while preserving rows and old snapshots.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AddDropAndSnapshot()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, label TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'first')", CancellationToken.None);
        var before = db.Current;
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ADD COLUMN quantity INT NOT NULL DEFAULT 7", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ADD IF NOT EXISTS quantity INT DEFAULT 9", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ADD note TEXT", CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, label) VALUES (2, 'second')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT quantity, note FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0][Quantity]).IsEqualTo(Backfill);
        await Assert.That(rows[1][Quantity]).IsEqualTo(Backfill);
        await Assert.That(rows[0]["note"]).IsNull();
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items DROP COLUMN label", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items DROP IF EXISTS label", CancellationToken.None)).IsEqualTo(0L);
        var oldRows = await before.QuerySql("SELECT label FROM items", CancellationToken.None).ToArrayAsync();
        await Assert.That(oldRows[0]["label"]).IsEqualTo(FirstLabel);
    }

    /// <summary>Renames preserve values and leave the original snapshot queryable.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RenameTableAndColumn()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, label TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'first')", CancellationToken.None);
        var before = db.Current;
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items RENAME COLUMN label TO title", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items RENAME TO renamed", CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO renamed VALUES (2, 'second')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT title FROM renamed ORDER BY id", CancellationToken.None).ToArrayAsync();
        var oldRows = await before.QuerySql("SELECT label FROM items", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["title"]).IsEqualTo(FirstLabel);
        await Assert.That(rows[1]["title"]).IsEqualTo("second");
        await Assert.That(oldRows[0]["label"]).IsEqualTo(FirstLabel);
    }

    /// <summary>Changing defaults and nullability validates old rows and affects later writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DefaultsAndNullability()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, NULL)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity SET NOT NULL", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("UPDATE items SET quantity = 1 WHERE id = 1", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity SET DEFAULT 5", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity SET NOT NULL", CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id) VALUES (2)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (3, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity DROP NOT NULL", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity DROP DEFAULT", CancellationToken.None)).IsEqualTo(0L);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id) VALUES (3)", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT quantity FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Quantity]).IsEqualTo(1);
        await Assert.That(rows[1][Quantity]).IsEqualTo(DefaultQuantity);
        await Assert.That(rows[2][Quantity]).IsNull();
    }

    /// <summary>Converts existing values with a USING expression.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChangeTypeUsingExpression()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 4)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN quantity TYPE BIGINT USING quantity + 1", CancellationToken.None)).IsEqualTo(0L);
        var oldRows = await before.QuerySql(SelectQuantity, CancellationToken.None).ToArrayAsync();
        var rows = await db.Current.QuerySql(SelectQuantity, CancellationToken.None).ToArrayAsync();
        await Assert.That(oldRows[0][Quantity]).IsEqualTo(Initial);
        await Assert.That(rows[0][Quantity]).IsEqualTo(Converted);
    }

    /// <summary>Building a primary key validates old rows and enforces subsequent writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AddPrimaryKeyValidatesRows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, label TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'a'), (1, 'b'), (NULL, 'c')", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(AddKey, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE label = 'b'", CancellationToken.None);
        before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(AddKey, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE label = 'c'", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync(AddKey, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'duplicate')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items VALUES (NULL, 'null')", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>A failed transaction rolls back its staged schema changes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedTransactionRollsBackAlter()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("ALTER TABLE items ADD COLUMN quantity INT DEFAULT 5", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1)", token);
            }, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(await db.ExecuteSqlAsync("ALTER TABLE items ADD COLUMN quantity INT DEFAULT 7", CancellationToken.None)).IsEqualTo(0L);
        var rows = await db.Current.QuerySql(SelectQuantity, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Quantity]).IsEqualTo(Backfill);
    }
}
