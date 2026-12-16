// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates SQL unique constraints across mutations.</summary>
public sealed class SqlUniqueTests
{
    /// <summary>Shared SQL declaration.</summary>
    private const string CreateItems = "CREATE TABLE items (id INTEGER PRIMARY KEY, code TEXT UNIQUE)";

    /// <summary>Expected pair count and second value.</summary>
    private const int Two = 2;

    /// <summary>Inline constraints reject duplicates while allowing multiple nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InlineUnique()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one'), (2, NULL), (3, NULL)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT INTO items VALUES (4, 'one')",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT INTO items VALUES (4, 'new'), (5, 'new')",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (4, 'new')", CancellationToken.None);
    }

    /// <summary>Composite constraints compare complete keys and allow null components.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositeUnique()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE pairs (id INTEGER PRIMARY KEY, a INTEGER, b INTEGER, UNIQUE (a, b))",
            CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO pairs VALUES (1, 1, 1), (2, 1, 2), (3, NULL, 1), (4, NULL, 1), (5, 1, NULL), (6, 1, NULL)",
            CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT INTO pairs VALUES (7, 1, 1)",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT INTO pairs VALUES (7, 2, 1), (8, 2, 1)",
            CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("INSERT INTO pairs VALUES (7, 2, 1)", CancellationToken.None);
    }

    /// <summary>Updates may swap keys but cannot leave duplicate keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UpdateUniqueValues()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER UNIQUE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1), (2, 2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE items SET code = 3 - code", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT code FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["code"]).IsEqualTo(Two);
        await Assert.That(rows[1]["code"]).IsEqualTo(1);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "UPDATE items SET code = 1",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>A caught uniqueness failure rolls back its statement inside a transaction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaughtFailureDoesNotChangeTransaction()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one')", token);
                await Assert.That(async () => await tx.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'two'), (3, 'one')", token)).Throws<InvalidOperationException>();
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'two')", token);
            },
            CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
    }

    /// <summary>Deleting and truncating rows releases their unique keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DeleteAndTruncateReleaseKeys()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one'), (2, 'two')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DELETE FROM items WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (3, 'one')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("TRUNCATE TABLE items", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one'), (2, 'two')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
    }
}
