// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises generated column preservation during atomic schema edits.</summary>
public sealed class SqlGeneratedAlterTests
{
    /// <summary>Expected total.</summary>
    private const string Total = "total";

    /// <summary>Expected read total.</summary>
    private const string ReadTotal = "SELECT total FROM items";

    /// <summary>Expected initial quantity.</summary>
    private const int InitialQuantity = 4;

    /// <summary>Expected adjusted quantity.</summary>
    private const long AdjustedQuantity = 5L;

    /// <summary>Expected initial total.</summary>
    private const int InitialTotal = 8;

    /// <summary>Expected adjusted total.</summary>
    private const int AdjustedTotal = 10;

    /// <summary>Expected extra value.</summary>
    private const int ExtraValue = 3;

    /// <summary>Expected parent key.</summary>
    private const int ParentKey = 2;

    /// <summary>Adding, renaming, retyping and dropping preserve generated values and old snapshots.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AlterPreservesGeneratedColumns()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT, obsolete INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 4, 9)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ADD total INT GENERATED ALWAYS AS (quantity * 2) VIRTUAL", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ADD label TEXT GENERATED ALWAYS AS ('quantity') VIRTUAL", token);
        var before = db.Current;
        _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME COLUMN quantity TO amount", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN amount TYPE BIGINT USING amount + 1", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items DROP obsolete", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME COLUMN total TO doubled", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME TO products", token);
        var rows = await db.Current.QuerySql("SELECT amount, doubled, label FROM products", token).ToArrayAsync();
        await Assert.That(rows[0]["amount"]).IsEqualTo(AdjustedQuantity);
        await Assert.That(rows[0]["doubled"]).IsEqualTo(AdjustedTotal);
        await Assert.That(rows[0]["label"]).IsEqualTo("quantity");
        var oldRows = await before.QuerySql("SELECT quantity, total FROM items", token).ToArrayAsync();
        await Assert.That(oldRows[0]["quantity"]).IsEqualTo(InitialQuantity);
        await Assert.That(oldRows[0][Total]).IsEqualTo(InitialTotal);
        _ = await db.ExecuteSqlAsync("ALTER TABLE products DROP doubled", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE products DROP amount", token);
    }

    /// <summary>Invalid dependent drops and generated backfills leave the published snapshot intact.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidAlterIsAtomic()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT, total INT GENERATED ALWAYS AS (quantity * 2) VIRTUAL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, quantity) VALUES (1, 4)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items DROP quantity", token)).Throws<ArgumentException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items ADD invalid INT GENERATED ALWAYS AS (absent + 1) VIRTUAL", token)).Throws<ArgumentException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items ALTER total SET DEFAULT 1", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ADD extra INT DEFAULT 3", token);
        var rows = await db.Current.QuerySql("SELECT total, extra FROM items", token).ToArrayAsync();
        await Assert.That(rows[0][Total]).IsEqualTo(InitialTotal);
        await Assert.That(rows[0]["extra"]).IsEqualTo(ExtraValue);
    }

    /// <summary>Omitted generated types are inferred again when their inputs change type.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InferredTypesFollowAlteredInputs()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT, total GENERATED ALWAYS AS (quantity + 1))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, quantity) VALUES (1, 4)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ALTER quantity TYPE BIGINT", token);
        var rows = await db.Current.QuerySql(ReadTotal, token).ToArrayAsync();
        await Assert.That(rows[0][Total]).IsEqualTo(AdjustedQuantity);
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items DROP quantity", token)).Throws<ArgumentException>();
    }

    /// <summary>Parent relation edits preserve generated expressions on rebound children.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ParentEditsPreserveGeneratedChildren()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE parents (id INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE children (id INT PRIMARY KEY, parent INT REFERENCES parents(id), total INT GENERATED ALWAYS AS (abs(id)) VIRTUAL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO parents VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO children (id, parent) VALUES (-2, 1)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE parents RESTRICT", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("ALTER TABLE parents RENAME TO renamed", token);
        _ = await db.ExecuteSqlAsync("DROP TABLE renamed CASCADE", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE children RENAME COLUMN id TO child", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO children (child, parent) VALUES (-3, 99)", token);
        var rows = await db.Current.QuerySql("SELECT total FROM children ORDER BY total", token).ToArrayAsync();
        await Assert.That(rows[0][Total]).IsEqualTo(ParentKey);
        await Assert.That(rows[1][Total]).IsEqualTo(ExtraValue);
    }

    /// <summary>Generated alterations survive journal replay and checkpoint reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AlterRecoversFromJournalAndCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "generated.dbrx");
            var token = CancellationToken.None;
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, quantity INT)", token);
                _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 4)", token);
                await db.CheckpointAsync(token);
                _ = await db.ExecuteSqlAsync("ALTER TABLE items ADD total INT GENERATED ALWAYS AS (quantity * 2) VIRTUAL", token);
                _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME COLUMN quantity TO amount", token);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var rows = await db.Current.QuerySql(ReadTotal, token).ToArrayAsync();
                await Assert.That(rows[0][Total]).IsEqualTo(InitialTotal);
                await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE items DROP amount", token)).Throws<ArgumentException>();
                _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 5", token);
                await db.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            var recovered = await restored.Current.QuerySql(ReadTotal, token).ToArrayAsync();
            await Assert.That(recovered[0][Total]).IsEqualTo(AdjustedTotal);
            await Assert.That(async () => await restored.ExecuteSqlAsync("ALTER TABLE items ALTER total SET DEFAULT 1", token)).Throws<FormatException>();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
