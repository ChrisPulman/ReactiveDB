// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises updates driven by another relation.</summary>
public sealed class SqlUpdateFromTests
{
    /// <summary>Target rows for joined updates.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT PRIMARY KEY, amount INT, previous INT)";

    /// <summary>Original target values.</summary>
    private const string InsertItems = "INSERT INTO items VALUES (1, 10, 0), (2, 20, 0), (3, 30, 0)";

    /// <summary>Source rows for joined updates.</summary>
    private const string CreateChanges = "CREATE TABLE changes (id INT PRIMARY KEY, delta INT)";

    /// <summary>Output name for the target amount.</summary>
    private const string Amount = "amount";

    /// <summary>Output name for the previous target value.</summary>
    private const string Previous = "previous";

    /// <summary>Output name for the target identifier.</summary>
    private const string Id = "id";

    /// <summary>First original amount.</summary>
    private const int FirstAmount = 10;

    /// <summary>Second original amount.</summary>
    private const int SecondAmount = 20;

    /// <summary>First replacement amount.</summary>
    private const int FirstUpdated = 15;

    /// <summary>Second replacement amount.</summary>
    private const int SecondUpdated = 27;

    /// <summary>Matching rows and second target identifier.</summary>
    private const int Two = 2;

    /// <summary>Matches aliases and evaluates assignments against the original target row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AliasesAndSimultaneousAssignments()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync(InsertItems, token);
        _ = await db.ExecuteSqlAsync(CreateChanges, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 5), (2, 7)", token);
        const string sql = "UPDATE items AS t SET amount = t.amount + s.delta, previous = t.amount "
            + "FROM changes AS s WHERE t.id = s.id RETURNING id, amount, previous";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Two);
        var first = await db.Current.QuerySql("SELECT id, amount, previous FROM items WHERE id = 1", token).ToArrayAsync(token);
        await Assert.That(first[0][Amount]).IsEqualTo(FirstUpdated);
        await Assert.That(first[0][Previous]).IsEqualTo(FirstAmount);
        var second = await db.Current.QuerySql("SELECT id, amount, previous FROM items WHERE id = 2", token).ToArrayAsync(token);
        await Assert.That(second[0][Amount]).IsEqualTo(SecondUpdated);
        await Assert.That(second[0][Previous]).IsEqualTo(SecondAmount);
        var firstReturned = false;
        var secondReturned = false;
        foreach (var row in rows)
        {
            firstReturned |= Equals(row[Id], 1) && Equals(row[Amount], FirstUpdated);
            secondReturned |= Equals(row[Id], Two) && Equals(row[Previous], SecondAmount);
        }

        await Assert.That(firstReturned).IsTrue();
        await Assert.That(secondReturned).IsTrue();
    }

    /// <summary>Filters a derived input before applying it to the destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DerivedSource()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync(InsertItems, token);
        _ = await db.ExecuteSqlAsync(CreateChanges, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 5), (2, 7)", token);
        const string sql = "UPDATE items AS t SET amount = s.delta FROM "
            + "(SELECT id, delta FROM changes WHERE id = 2) AS s WHERE t.id = s.id RETURNING id, amount";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int expected = 7;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(Two);
        await Assert.That(rows[0][Amount]).IsEqualTo(expected);
        var untouched = await db.Current.QuerySql("SELECT amount FROM items WHERE id = 1", token).ToArrayAsync(token);
        await Assert.That(untouched[0][Amount]).IsEqualTo(FirstAmount);
    }

    /// <summary>Reads the original table when it is also used as an update source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelfJoinUsesOriginalRows()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync(InsertItems, token);
        const string sql = "UPDATE items AS t SET amount = s.amount FROM items AS s WHERE t.id = s.id + 1 RETURNING id, amount";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Two);
        var stored = await db.Current.QuerySql("SELECT amount FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored[1][Amount]).IsEqualTo(FirstAmount);
        await Assert.That(stored[2][Amount]).IsEqualTo(SecondAmount);
    }

    /// <summary>Uses one matching source row when a target has multiple matches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateMatchesUseFirstSourceRow()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync(InsertItems, token);
        const string sql = "UPDATE items AS t SET amount = s.val FROM "
            + "(SELECT id, val FROM (VALUES (1, 8), (1, 9)) AS input(id, val) ORDER BY val) AS s "
            + "WHERE t.id = s.id RETURNING id, amount";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int first = 8;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(first);
    }

    /// <summary>Rolls back a joined update when the final unique index would contain a duplicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstraintFailureLeavesPriorRowsIntact()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, amount INT UNIQUE)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20)", token);
        _ = await db.ExecuteSqlAsync(CreateChanges, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 20)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "UPDATE items AS t SET amount = s.delta FROM changes AS s WHERE t.id = s.id",
            token)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql("SELECT amount FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows[0][Amount]).IsEqualTo(FirstAmount);
        await Assert.That(rows[1][Amount]).IsEqualTo(SecondAmount);
    }
}
