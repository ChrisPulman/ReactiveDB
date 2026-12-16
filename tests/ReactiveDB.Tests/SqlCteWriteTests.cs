// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises common table expressions preceding SQL writes.</summary>
public sealed class SqlCteWriteTests
{
    /// <summary>Identifier column.</summary>
    private const string Id = "id";

    /// <summary>Amount column.</summary>
    private const string Amount = "amount";

    /// <summary>Second identifier and expected row count.</summary>
    private const int Two = 2;

    /// <summary>Third identifier.</summary>
    private const int Three = 3;

    /// <summary>Original first amount.</summary>
    private const int Ten = 10;

    /// <summary>Original second amount.</summary>
    private const int Twenty = 20;

    /// <summary>Replacement amount.</summary>
    private const int Thirty = 30;

    /// <summary>Reads dependent and renamed expressions through a derived query in an insert.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertSelectWithDependentExpressions()
    {
        var database = await CreateAsync();
        const string sql = "WITH first AS (SELECT id, amount FROM changes), "
            + "second (key, value) AS MATERIALIZED (SELECT id, amount FROM first WHERE id = 3) "
            + "INSERT INTO items SELECT key, value FROM (SELECT key, value FROM second) AS source RETURNING id, amount";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(Three);
        await Assert.That(rows[0][Amount]).IsEqualTo(Thirty);
        var stored = await database.Current.QuerySql("SELECT amount FROM items WHERE id = 3", CancellationToken.None).ToArrayAsync();
        await Assert.That(stored[0][Amount]).IsEqualTo(Thirty);
    }

    /// <summary>A CTE shadows a catalog source for a joined update.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UpdateFromShadowsCatalog()
    {
        var database = await CreateAsync();
        const string sql = "WITH changes AS NOT MATERIALIZED (SELECT id, amount FROM items WHERE id = 2) "
            + "UPDATE items AS t SET amount = s.amount FROM changes AS s WHERE t.id = 1 RETURNING id, amount";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(Twenty);
        var source = await database.Current.QuerySql("SELECT amount FROM changes WHERE id = 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(source[0][Amount]).IsEqualTo(Thirty);
    }

    /// <summary>Uses a derived query over a CTE to select rows for deletion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeleteUsingDerivedExpression()
    {
        var database = await CreateAsync();
        const string sql = "WITH selected AS (SELECT id FROM changes WHERE id = 1) "
            + "DELETE FROM items AS t USING (SELECT id FROM selected) AS s WHERE t.id = s.id RETURNING id, amount";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(Ten);
        var remaining = await database.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(remaining.Length).IsEqualTo(1);
        await Assert.That(remaining[0][Id]).IsEqualTo(Two);
    }

    /// <summary>Feeds a merge from a CTE and returns both updated and inserted rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MergeFromExpression()
    {
        var database = await CreateAsync();
        const string sql = "WITH source AS (SELECT id, amount FROM changes) "
            + "MERGE INTO items AS t USING source AS s ON t.id = s.id "
            + "WHEN MATCHED THEN UPDATE SET amount = s.amount "
            + "WHEN NOT MATCHED THEN INSERT (id, amount) VALUES (s.id, s.amount) RETURNING id, amount";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Two);
        var keys = new HashSet<object?>();
        foreach (var row in rows)
        {
            _ = keys.Add(row[Id]);
            await Assert.That(row[Amount]).IsEqualTo(Thirty);
        }

        await Assert.That(keys.SetEquals([1, Three])).IsTrue();
        var stored = await database.Current.QuerySql("SELECT id, amount FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(stored.Length).IsEqualTo(Three);
        await Assert.That(stored[0][Amount]).IsEqualTo(Thirty);
        await Assert.That(stored[1][Amount]).IsEqualTo(Twenty);
        await Assert.That(stored[2][Id]).IsEqualTo(Three);
        await Assert.That(stored[2][Amount]).IsEqualTo(Thirty);
    }

    /// <summary>Executes a CTE write only when its signal is subscribed and reevaluates it on each subscription.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColdReturningSignal()
    {
        var database = await CreateAsync();
        var before = database.Current;
        const string sql = "WITH selected AS (SELECT id FROM changes WHERE id = 1) "
            + "DELETE FROM items AS t USING selected AS s WHERE t.id = s.id RETURNING id";
        var signal = database.ExecuteReturningSignal(sql);
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var rows = await signal.CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That((await signal.CollectArrayAsync()).Length).IsEqualTo(0);
    }

    /// <summary>Creates target and source tables for the tests.</summary>
    /// <returns>An initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, amount INT)", token);
        _ = await database.ExecuteSqlAsync("CREATE TABLE changes (id INT PRIMARY KEY, amount INT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 30), (3, 30)", token);
        return database;
    }
}
