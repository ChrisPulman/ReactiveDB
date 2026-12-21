// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persisted types of window reductions independently of their input values.</summary>
public sealed class WindowReductionTypeTests
{
    /// <summary>Expected declarations in projection order.</summary>
    private const string ExpectedTypes = "HUGEINT, DOUBLE, INTEGER, VARCHAR, INTEGER[], VARCHAR[], BOOLEAN, BOOLEAN, BIGINT";

    /// <summary>Checks list materialization when the scalar argument has no static declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InferredList()
    {
        var database = new Database();
        await database.ExecuteSqlAsync(
            "CREATE TABLE inferred AS SELECT list(upper('text')) OVER () AS items FROM range(1)",
            CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT items[1] AS item FROM inferred", CancellationToken.None).SingleAsync();
        await Assert.That(row["item"]).IsEqualTo("TEXT");
    }

    /// <summary>Empty, null and populated input retain reduction types through CTAS and named frames.</summary>
    /// <param name="predicate">Source filter.</param>
    /// <param name="empty">Whether there are no input rows.</param>
    /// <param name="populated">Whether the row has non-null inputs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FALSE", true, false)]
    [Arguments("id = 1", false, false)]
    [Arguments("id = 2", false, true)]
    public async Task WindowTypesAreStable(string predicate, bool empty, bool populated)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, n INTEGER, s VARCHAR, flag BOOLEAN)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, NULL, NULL, NULL), (2, 7, 'ok', true)", CancellationToken.None);
        await database.ExecuteSqlAsync(
            "CREATE TABLE results AS SELECT SUM(n) OVER w AS total, AVG(n) OVER w AS mean, MIN(n) OVER w AS low, MAX(s) OVER w AS high, "
            + "LIST(n) OVER w AS nums, ARRAY_AGG(s) OVER w AS texts, BOOL_AND(flag) OVER w AS every, BOOL_OR(flag) OVER w AS some, "
            + $"COUNT(n) OVER w AS counted FROM source WHERE {predicate} WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)",
            CancellationToken.None);
        var schema = await database.Current.QuerySql(
            "SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('results')",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["types"]).IsEqualTo(ExpectedTypes);
        var rows = await database.Current.QuerySql(
            "SELECT total, mean, low, high, nums[1] AS first_num, texts[1] AS first_text, every, some, counted FROM results",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : 1);
        if (empty)
        {
            return;
        }

        var row = rows[0];
        if (populated)
        {
            const int value = 7;
            const double mean = 7;
            await Assert.That(row["total"]?.ToString()).IsEqualTo("7");
            await Assert.That(row["mean"]).IsEqualTo(mean);
            await Assert.That(row["low"]).IsEqualTo(value);
            await Assert.That(row["high"]).IsEqualTo("ok");
            await Assert.That(row["first_num"]).IsEqualTo(value);
            await Assert.That(row["first_text"]).IsEqualTo("ok");
            await Assert.That((bool?)row["every"]).IsTrue();
            await Assert.That((bool?)row["some"]).IsTrue();
            await Assert.That(row["counted"]).IsEqualTo(1L);
        }
        else
        {
            await Assert.That(row["total"]).IsNull();
            await Assert.That(row["mean"]).IsNull();
            await Assert.That(row["low"]).IsNull();
            await Assert.That(row["high"]).IsNull();
            await Assert.That(row["first_num"]).IsNull();
            await Assert.That(row["first_text"]).IsNull();
            await Assert.That(row["every"]).IsNull();
            await Assert.That(row["some"]).IsNull();
            await Assert.That(row["counted"]).IsEqualTo(0L);
        }
    }
}
