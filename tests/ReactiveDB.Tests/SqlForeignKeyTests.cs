// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates SQL foreign key constraints across mutations.</summary>
public sealed class SqlForeignKeyTests
{
    /// <summary>Referenced table.</summary>
    private const string CreateParent = "CREATE TABLE parent (id INTEGER PRIMARY KEY)";

    /// <summary>Dependent table.</summary>
    private const string CreateChild = "CREATE TABLE child (id INTEGER PRIMARY KEY, parent_id INTEGER REFERENCES parent(id))";

    /// <summary>Expected number of rows in a pair.</summary>
    private const int Two = 2;

    /// <summary>Inline references require a matching primary key unless the value is null.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InlineReference()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateParent, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateChild, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO parent VALUES (1)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (1, 1), (2, NULL)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO child VALUES (3, 2)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO child VALUES (3, 1), (4, 2)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (3, 1)", CancellationToken.None);
    }

    /// <summary>Composite references match a unique key and permit null components.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositeReference()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE parent (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER, UNIQUE (a, b))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE child (id INTEGER PRIMARY KEY, x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES parent(a, b))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO parent VALUES (1, 10, 20), (2, 30, 40)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (1, 10, 20), (2, NULL, 99), (3, 99, NULL), (4, NULL, NULL)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO child VALUES (5, 10, 40)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (5, 30, 40)", CancellationToken.None);
    }

    /// <summary>Child updates must leave each non-null reference valid.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UpdateChildReference()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateParent, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateChild, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO parent VALUES (1), (2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (1, 1), (2, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE child SET parent_id = 2 WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE child SET parent_id = NULL WHERE id = 1", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE child SET parent_id = 3", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("UPDATE child SET parent_id = 1 WHERE id = 2", CancellationToken.None);
    }

    /// <summary>Referenced parent rows cannot be removed or have their keys changed.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ParentMutationsRespectReferences()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateParent, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateChild, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO parent VALUES (1), (2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO child VALUES (1, 1)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM parent WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE parent SET id = 3 WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("TRUNCATE TABLE parent", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("DELETE FROM parent WHERE id = 2", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DELETE FROM child WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("TRUNCATE TABLE parent", CancellationToken.None);
    }

    /// <summary>A caught foreign key violation rolls back the complete statement within a transaction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaughtFailureDoesNotChangeTransaction()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateParent, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateChild, CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO parent VALUES (1)", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO child VALUES (1, 1)", token);
                await Assert.That(async () => await tx.ExecuteSqlAsync("INSERT INTO child VALUES (2, 1), (3, 2)", token)).Throws<InvalidOperationException>();
                _ = await tx.ExecuteSqlAsync("INSERT INTO child VALUES (2, 1)", token);
            },
            CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM child ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
    }

    /// <summary>Parent table dependencies prevent dropping or replacing the referenced table.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReferencedTableCannotBeDroppedOrReplaced()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateParent, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(CreateChild, CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE parent", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE OR REPLACE TABLE parent (id INTEGER PRIMARY KEY)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("DROP TABLE child", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DROP TABLE parent", CancellationToken.None);
    }
}
