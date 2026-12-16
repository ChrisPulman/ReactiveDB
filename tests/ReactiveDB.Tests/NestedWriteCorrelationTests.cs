// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests nested query operands correlated to write targets.</summary>
public sealed class NestedWriteCorrelationTests
{
    /// <summary>Expected target count.</summary>
    private const int TargetCount = 3;

    /// <summary>Expected first delta.</summary>
    private const int FirstDelta = 4;

    /// <summary>Expected second delta.</summary>
    private const int SecondDelta = 6;

    /// <summary>Expected first quantity.</summary>
    private const int FirstQuantity = 10;

    /// <summary>Expected second quantity.</summary>
    private const int SecondQuantity = 20;

    /// <summary>Expected last quantity.</summary>
    private const int LastQuantity = 30;

    /// <summary>Expected updated quantity.</summary>
    private const int UpdatedQuantity = 99;

    /// <summary>Expected changed.</summary>
    private const long Changed = 2L;

    /// <summary>Statement-local source rows.</summary>
    private const string Changes = "WITH changes(id, delta) AS (VALUES (1, 4), (2, 6)) ";

    /// <summary>Ordered target rows.</summary>
    private const string Read = "SELECT id, qty FROM items ORDER BY id";

    /// <summary>Resolves the target alias through two query levels in an assignment.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UpdateAssignmentUsesGrandparentTarget()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string sql = "UPDATE items t SET qty = (SELECT c.delta FROM changes c "
            + "WHERE EXISTS (SELECT i.id FROM items i WHERE i.id = t.id AND i.id = c.id)) WHERE t.id < 3";
        await Assert.That(await db.ExecuteSqlAsync(Changes + sql, token)).IsEqualTo(Changed);
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(TargetCount);
        await Assert.That(rows[0]["qty"]).IsEqualTo(FirstDelta);
        await Assert.That(rows[1]["qty"]).IsEqualTo(SecondDelta);
        await Assert.That(rows[2]["qty"]).IsEqualTo(LastQuantity);
    }

    /// <summary>Resolves the target alias through nested predicates in an update filter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UpdateFilterUsesGrandparentTarget()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string sql = "UPDATE items t SET qty = 99 WHERE EXISTS (SELECT c.id FROM changes c "
            + "WHERE EXISTS (SELECT i.id FROM items i WHERE i.id = t.id AND i.id = c.id))";
        await Assert.That(await db.ExecuteSqlAsync(Changes + sql, token)).IsEqualTo(Changed);
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(TargetCount);
        await Assert.That(rows[0]["qty"]).IsEqualTo(UpdatedQuantity);
        await Assert.That(rows[1]["qty"]).IsEqualTo(UpdatedQuantity);
        await Assert.That(rows[2]["qty"]).IsEqualTo(LastQuantity);
    }

    /// <summary>Deletes only targets matched by a nested grandparent correlation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeleteFilterUsesGrandparentTarget()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string sql = "DELETE FROM items t WHERE EXISTS (SELECT c.id FROM changes c "
            + "WHERE EXISTS (SELECT i.id FROM items i WHERE i.id = t.id AND i.id = c.id))";
        await Assert.That(await db.ExecuteSqlAsync(Changes + sql, token)).IsEqualTo(Changed);
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(TargetCount);
        await Assert.That(rows[0]["qty"]).IsEqualTo(LastQuantity);
    }

    /// <summary>Preserves every target when a nested correlated scalar returns multiple rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedScalarErrorRollsBackUpdate()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string sql = "UPDATE items t SET qty = (SELECT (SELECT i.id FROM items i WHERE i.id <= t.id) "
            + "FROM changes c WHERE c.id = t.id)";
        await Assert.That(async () => await db.ExecuteSqlAsync(Changes + sql, token)).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(TargetCount);
        await Assert.That(rows[0]["qty"]).IsEqualTo(FirstQuantity);
        await Assert.That(rows[1]["qty"]).IsEqualTo(SecondQuantity);
        await Assert.That(rows[2]["qty"]).IsEqualTo(LastQuantity);
    }

    /// <summary>Creates three distinct target rows.</summary>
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
