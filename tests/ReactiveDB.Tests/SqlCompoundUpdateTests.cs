// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound equality keys in updates driven by another relation.</summary>
public sealed class SqlCompoundUpdateTests
{
    /// <summary>Returned measurement.</summary>
    private const string Amount = "amount";

    /// <summary>Both differently named key columns must match, including inside parentheses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompoundKeysMatchBothComponents()
    {
        const long changed = 2;
        const int firstAmount = 11;
        const int secondAmount = 22;
        const int untouchedAmount = 30;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, region INT, amount INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 10), (1, 2, 20), (2, 1, 30)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE changes (item_id INT, area INT, replacement INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 1, 11), (1, 2, 22), (2, 2, 99)", default);
        const string update = "UPDATE items AS target SET amount = source.replacement FROM changes AS source "
            + "WHERE (target.id = source.item_id AND source.area = target.region)";
        await Assert.That(await db.ExecuteSqlAsync(update, default)).IsEqualTo(changed);
        var rows = await db.Current.QuerySql("SELECT amount FROM items ORDER BY id, region", default).ToArrayAsync();
        await Assert.That(rows[0][Amount]).IsEqualTo(firstAmount);
        await Assert.That(rows[1][Amount]).IsEqualTo(secondAmount);
        await Assert.That(rows[2][Amount]).IsEqualTo(untouchedAmount);
    }

    /// <summary>Duplicate compound source keys retain the first row within the buffer limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateCompoundKeysUseFirstSourceRowAtCapacity()
    {
        const int firstAmount = 8;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, region INT, amount INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2, 0)", default);
        _ = await db.ExecuteSqlAsync("SET buffer_max_rows TO 2", default);
        const string update = "UPDATE items AS t SET amount = s.val FROM "
            + "(VALUES (1, 2, 8), (1, 2, 9), (1, 2, 10)) AS s(item_id, area, val) "
            + "WHERE t.id = s.item_id AND t.region = s.area RETURNING amount";
        var rows = await db.ExecuteReturningAsync(update, default);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(firstAmount);
    }

    /// <summary>SQL equality matches mixed numeric types but never matches a null key component.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompoundKeysHandleMixedNumericTypesAndNulls()
    {
        const int matchedAmount = 40;
        const int nullSecondAmount = 20;
        const int nullFirstAmount = 30;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, region BIGINT, amount INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2, 10), (1, NULL, 20), (NULL, 2, 30)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE changes (item_id BIGINT, area INT, replacement INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 2, 40), (1, NULL, 50), (NULL, 2, 60)", default);
        const string update = "UPDATE items AS t SET amount = s.replacement FROM changes AS s "
            + "WHERE t.id = s.item_id AND t.region = s.area";
        await Assert.That(await db.ExecuteSqlAsync(update, default)).IsEqualTo(1L);
        var matched = await db.Current.QuerySql("SELECT amount FROM items WHERE id = 1 AND region = 2", default).SingleAsync();
        var nullSecond = await db.Current.QuerySql("SELECT amount FROM items WHERE region IS NULL", default).SingleAsync();
        var nullFirst = await db.Current.QuerySql("SELECT amount FROM items WHERE id IS NULL", default).SingleAsync();
        await Assert.That(matched[Amount]).IsEqualTo(matchedAmount);
        await Assert.That(nullSecond[Amount]).IsEqualTo(nullSecondAmount);
        await Assert.That(nullFirst[Amount]).IsEqualTo(nullFirstAmount);
    }

    /// <summary>Equal numeric hashes still require equality on every component.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollisionDoesNotMatch()
    {
        const int replacement = 17;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (site INT, sensor BIGINT, amount INT)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE incoming (site INT, sensor BIGINT, sample INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (1, 4294967297, 1)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO incoming VALUES (1, 0, 2), (1, 4294967297, 17)", default);
        const string sql = "UPDATE readings t SET amount = s.sample FROM incoming s WHERE t.site = s.site AND t.sensor = s.sensor RETURNING amount";
        var rows = await db.ExecuteReturningAsync(sql, default);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(replacement);
    }

    /// <summary>A hash miss must not bypass incompatible operand errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompatibleTypes()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (site VARCHAR, sensor INT)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE incoming (site VARCHAR, sensor VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES ('X', 1)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO incoming VALUES ('X', '1')", default);
        const string sql = "DELETE FROM readings t USING incoming s WHERE t.site = s.site AND t.sensor = s.sensor";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, default)).Throws<InvalidOperationException>();
        await Assert.That(await db.Current.QuerySql("SELECT site FROM readings", default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Application tables with unknown key declarations retain scan semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedColumns()
    {
        var db = new Database();
        var items = new TableDefinition<int, int>("items", static row => row)
            .WithColumn("id", static row => row)
            .WithColumn("site", static row => row);
        _ = await db.WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.Create(items).InsertAsync([1], token);
            },
            CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE incoming (site INT, id INT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO incoming VALUES (1, 1)", default);
        const string sql = "DELETE FROM items t USING incoming s WHERE t.site = s.site AND t.id = s.id";
        await Assert.That(await db.ExecuteSqlAsync(sql, default)).IsEqualTo(1L);
    }
}
