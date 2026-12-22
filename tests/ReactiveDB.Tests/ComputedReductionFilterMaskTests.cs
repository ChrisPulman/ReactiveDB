// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared and independent filters for computed aggregate inputs.</summary>
public sealed class ComputedReductionFilterMaskTests
{
    /// <summary>Two complete batches and a partial tail.</summary>
    private const int MultiBatchRows = (SqlVectorizedScan.Capacity * 2) + 3;

    /// <summary>Aggregate expressions sharing one filter and using another disjoint filter.</summary>
    private const string Terms = "COUNT(*) FILTER (WHERE g = 0) AS first_rows, "
        + "COUNT(a) FILTER (WHERE g = 0) AS first_values, "
        + "COUNT(a + 1) FILTER (WHERE g = 0) AS first_computed, "
        + "SUM(a + 1) FILTER (WHERE g = 0) AS first_sum, "
        + "AVG(a + 1) FILTER (WHERE g = 0) AS first_average, "
        + "MIN(a + 1) FILTER (WHERE g = 0) AS first_min, "
        + "MAX(a + 1) FILTER (WHERE g = 0) AS first_max, "
        + "COUNT(DISTINCT a + 1) FILTER (WHERE g = 0) AS first_distinct, "
        + "COUNT(*) FILTER (WHERE g = 1) AS second_rows, "
        + "SUM(a + 1) FILTER (WHERE g = 1) AS second_sum, "
        + "SUM(a + 1) AS all_sum";

    /// <summary>Expected plan without an outer filter.</summary>
    private const string LocalPlan = "scan, aggregate filter, computed input, aggregate";

    /// <summary>Expected plan with an outer filter.</summary>
    private const string OuterPlan = "scan, filter, aggregate filter, computed input, aggregate";

    /// <summary>Expected grouped plan without an outer filter.</summary>
    private const string GroupPlan = "scan, aggregate filter, computed input, grouped aggregate";

    /// <summary>Expected grouped plan with an outer filter.</summary>
    private const string OuterGroupPlan = "scan, filter, aggregate filter, computed input, grouped aggregate";

    /// <summary>All masks preserve row-engine results across empty, partial and multiple batches.</summary>
    /// <param name="rows">Input row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(MultiBatchRows)]
    public async Task SharedAndDisjointMasksAgreeAcrossBatches(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        const string select = $"SELECT {Terms} FROM t";
        string[] queries = [select, $"{select} WHERE k >= 2", $"SELECT k, {Terms} FROM t GROUP BY k", $"SELECT k, {Terms} FROM t WHERE k >= 2 GROUP BY k"];
        string[] plans = [LocalPlan, OuterPlan, GroupPlan, OuterGroupPlan];
        for (var index = 0; index < queries.Length; index++)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, queries[index], plans[index]);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Asserts concrete counts and totals when masks share and exclude nullable values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedAndDirectInputsUseTheirOwnMask()
    {
        const long three = 3;
        const long two = 2;
        const long five = 5;
        const long secondSum = 9;
        const long total = 24;
        const decimal average = 2.5M;
        const int minimum = 2;
        const int maximum = 3;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, g INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,0), (2,0), (NULL,0), (4,1), (3,1), (9,2)", CancellationToken.None);
        const string sql = $"SELECT {Terms} FROM t";
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, LocalPlan);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first_rows"]).IsEqualTo(three);
        await Assert.That(row["first_values"]).IsEqualTo(two);
        await Assert.That(row["first_computed"]).IsEqualTo(two);
        await Assert.That(Convert.ToInt64(row["first_sum"])).IsEqualTo(five);
        await Assert.That(Convert.ToDecimal(row["first_average"])).IsEqualTo(average);
        await Assert.That(row["first_min"]).IsEqualTo(minimum);
        await Assert.That(row["first_max"]).IsEqualTo(maximum);
        await Assert.That(row["first_distinct"]).IsEqualTo(two);
        await Assert.That(row["second_rows"]).IsEqualTo(two);
        await Assert.That(Convert.ToInt64(row["second_sum"])).IsEqualTo(secondSum);
        await Assert.That(Convert.ToInt64(row["all_sum"])).IsEqualTo(total);
    }
}
