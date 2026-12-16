// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests statement-local query expressions against the original target snapshot.</summary>
public sealed class SqlWriteOperandTests
{
    /// <summary>Value column.</summary>
    private const string Qty = "qty";

    /// <summary>Source rows.</summary>
    private const string Changes = "WITH changes(id, delta) AS (VALUES (1, 4), (2, 6)) ";

    /// <summary>Ordered target values.</summary>
    private const string Read = "SELECT qty FROM items ORDER BY id";

    /// <summary>Common pair count.</summary>
    private const int Two = 2;

    /// <summary>Checks correlated WHERE and SET operands over the same materialization.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorrelatedUpdate()
    {
        var db = await CreateAsync();
        const string update = "UPDATE items t SET qty = qty + (SELECT delta FROM changes c WHERE c.id = t.id) "
            + "WHERE EXISTS (SELECT id FROM changes s WHERE s.id = t.id) RETURNING id, qty";
        var rows = await db.ExecuteReturningAsync($"{Changes}{update}", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Two);
        var stored = await db.Current.QuerySql(Read, CancellationToken.None).ToArrayAsync();
        const int first = 14;
        const int second = 26;
        const int third = 30;
        await Assert.That(stored[0][Qty]).IsEqualTo(first);
        await Assert.That(stored[1][Qty]).IsEqualTo(second);
        await Assert.That(stored[2][Qty]).IsEqualTo(third);
    }

    /// <summary>Evaluates membership and uncorrelated scalar queries once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MembershipAndScalar()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string update = "UPDATE items SET qty = (SELECT MAX(qty) FROM items) WHERE id IN (SELECT id FROM items WHERE id < 3)";
        await Assert.That(await db.ExecuteSqlAsync(update, token)).IsEqualTo((long)Two);
        const string delete = "DELETE FROM items WHERE (SELECT MIN(qty) FROM items) = 30 AND id NOT IN (SELECT id FROM changes) RETURNING id";
        var removed = await db.ExecuteReturningAsync($"{Changes}{delete}", token);
        const int third = 3;
        await Assert.That(removed.Count).IsEqualTo(1);
        await Assert.That(removed[0]["id"]).IsEqualTo(third);
    }

    /// <summary>Correlates a predicate to a joined row and selects only matching targets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinedOperand()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string update = "UPDATE items t SET qty = s.delta FROM changes s WHERE t.id = s.id "
            + "AND EXISTS (SELECT id FROM changes c WHERE c.id = s.id)";
        await Assert.That(await db.ExecuteSqlAsync($"{Changes}{update}", token)).IsEqualTo((long)Two);
        const string delete = "DELETE FROM items t USING changes s WHERE t.id = s.id AND s.id IN (SELECT id FROM changes)";
        await Assert.That(await db.ExecuteSqlAsync($"{Changes}{delete}", token)).IsEqualTo((long)Two);
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Detects invalid operands and rejects unrelated catalog changes.</summary>
    /// <param name="body">Invalid outer statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP TABLE items")]
    [Arguments("UPDATE items SET qty = (SELECT id, delta FROM changes)")]
    [Arguments("DELETE FROM items WHERE id IN (SELECT id, delta FROM changes)")]
    public async Task InvalidBodyPreservesTarget(string body)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        await Assert.That(async () => await db.ExecuteSqlAsync($"{Changes}{body}", token)).Throws<FormatException>();
        const int original = 3;
        await Assert.That(await db.Current.QuerySql(Read, token).CountAsync(token)).IsEqualTo(original);
    }

    /// <summary>Rolls back an invalid scalar result without publishing any changed target.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarCardinality()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string update = "UPDATE items t SET qty = (SELECT qty FROM items i WHERE i.id <= t.id)";
        await Assert.That(async () => await db.ExecuteSqlAsync(update, token)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        const int second = 20;
        await Assert.That(rows[1][Qty]).IsEqualTo(second);
    }

    /// <summary>Shares one allocation between the assignment and filter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaterializesOnce()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE ids", token);
        const string update = "WITH numbered AS MATERIALIZED (SELECT nextval('ids') AS n FROM range(1)) "
            + "UPDATE items SET qty = (SELECT n FROM numbered) WHERE id IN (SELECT n FROM numbered) RETURNING qty";
        var rows = await db.ExecuteReturningAsync(update, token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Qty]).IsEqualTo(1);
        var next = await db.ExecuteReturningAsync("SELECT nextval('ids') AS n", token);
        await Assert.That(next[0]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Keeps unused names private and reads the catalog fallback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogFallback()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string update = "UPDATE items t SET qty = s.qty FROM items s WHERE s.id = t.id AND s.id = 1";
        await Assert.That(await db.ExecuteSqlAsync($"{Changes}{update}", token)).IsEqualTo(1L);
        const string read = "SELECT id FROM changes";
        await Assert.That(async () => await db.ExecuteReturningAsync($"{Changes}{read}", token)).Throws<FormatException>();
    }

    /// <summary>Supplies three distinct targets.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20), (3, 30)", token);
        return db;
    }
}
