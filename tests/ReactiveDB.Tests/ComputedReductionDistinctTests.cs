// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct reductions over computed numeric inputs.</summary>
public sealed class ComputedReductionDistinctTests
{
    /// <summary>Two complete batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Computed inputs combined with a local aggregate filter.</summary>
    private const string LocalPlan = "scan, aggregate filter, computed input, aggregate";

    /// <summary>Grouped computed inputs combined with a local aggregate filter.</summary>
    private const string LocalGroupedPlan = "scan, aggregate filter, computed input, grouped aggregate";

    /// <summary>Unfiltered computed aggregate plan.</summary>
    private const string AggregatePlan = "scan, computed input, aggregate";

    /// <summary>Unfiltered grouped computed aggregate plan.</summary>
    private const string GroupedPlan = "scan, computed input, grouped aggregate";

    /// <summary>Repeated, filtered and unfiltered distinct computations.</summary>
    private const string Terms = "COUNT(DISTINCT a + 1) AS integers, COUNT(DISTINCT a + 1) AS repeated, "
        + "COUNT(DISTINCT a + 1) FILTER (WHERE flag = 1) AS selected, "
        + "COUNT(DISTINCT b // 2) AS longs, COUNT(DISTINCT d * 2) AS doubles";

    /// <summary>Checks duplicate elimination and null handling against independent expected counts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctComputedInputs_ReturnExpectedGlobalAndGroupedCounts()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, a INTEGER, b BIGINT, d DOUBLE, flag INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, 2, 10, 1.5, 1), (0, 2, 10, 1.5, 0), (0, 4, 20, 2.5, 1), (0, NULL, NULL, NULL, 1), "
            + "(1, -2, -10, -1.5, 1), (1, -2, -10, -1.5, 1), (1, 0, 0, 0.0, 0), (1, NULL, NULL, NULL, 1)", CancellationToken.None);
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t", LocalPlan);
        await Assert.That(global).IsEqualTo("integers=Int64:4;repeated=Int64:4;selected=Int64:3;longs=Int64:4;doubles=Int64:4;\n");

        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT g, {Terms} FROM t GROUP BY g", LocalGroupedPlan);
        string[] expected =
        [
            "g=Int32:0;integers=Int64:2;repeated=Int64:2;selected=Int64:2;longs=Int64:2;doubles=Int64:2;",
            "g=Int32:1;integers=Int64:2;repeated=Int64:2;selected=Int64:1;longs=Int64:2;doubles=Int64:2;",
        ];
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Compares global and grouped reductions across empty and multi-batch scans.</summary>
    /// <param name="rows">Number of generated input rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(RecordCount)]
    public async Task DistinctComputedInputs_MatchRowExecutionAcrossBatches(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        const string terms = "COUNT(DISTINCT a + 1) AS first_count, COUNT(DISTINCT a + 1) AS again, "
            + "COUNT(DISTINCT b // 2) AS longs, COUNT(DISTINCT d * 2) AS doubles, "
            + "COUNT(DISTINCT a + 1) FILTER (WHERE k > 2) AS selected";
        (string Sql, string Plan)[] queries =
        [
            ($"SELECT {terms} FROM t", LocalPlan),
            ($"SELECT {terms} FROM t WHERE g = 1", "scan, filter, aggregate filter, computed input, aggregate"),
            ($"SELECT g, {terms} FROM t GROUP BY g", LocalGroupedPlan),
            ($"SELECT g, {terms} FROM t WHERE k > 2 GROUP BY g", "scan, filter, aggregate filter, computed input, grouped aggregate"),
            ("SELECT COUNT(DISTINCT b // 2) AS longs, COUNT(DISTINCT d * 2) AS doubles FROM t", AggregatePlan),
            ("SELECT g, COUNT(DISTINCT b // 2) AS longs, COUNT(DISTINCT d * 2) AS doubles FROM t GROUP BY g", GroupedPlan),
            ("SELECT COUNT(DISTINCT a + 1) AS c FROM t WHERE k > 2", "scan, filter, computed input, aggregate"),
            ("SELECT g, COUNT(DISTINCT a + 1) AS c FROM t WHERE k > 2 GROUP BY g", "scan, filter, computed input, grouped aggregate"),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
