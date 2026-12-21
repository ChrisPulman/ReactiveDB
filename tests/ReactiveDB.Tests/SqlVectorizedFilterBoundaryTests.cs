// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate-local selection across empty and bounded scan batches.</summary>
public sealed class SqlVectorizedFilterBoundaryTests
{
    /// <summary>Exercises empty input, full batches and a partial trailing batch.</summary>
    /// <param name="rows">Input row count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(SqlVectorizedScan.Capacity)]
    [Arguments(SqlVectorizedScan.Capacity + 1)]
    [Arguments(SqlVectorizedScan.Capacity * 2)]
    public async Task GlobalAndGroupedBoundaries(int rows)
    {
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(*) FILTER (WHERE a > 1000) AS absent, SUM(a) FILTER (WHERE a > 1000) AS missing, "
            + "COUNT(n) FILTER (WHERE n IS NULL) AS null_count, SUM(n) FILTER (WHERE n IS NULL) AS null_sum, COUNT(*) AS all_rows FROM t",
            SqlVectorizedFixture.LocalAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT g, COUNT(*) FILTER (WHERE a > 1000) AS absent, MIN(a) FILTER (WHERE a > 1000) AS missing, "
            + "COUNT(n) FILTER (WHERE n IS NULL) AS null_count, MAX(n) FILTER (WHERE n IS NULL) AS null_max, COUNT(*) AS all_rows FROM t GROUP BY g ORDER BY g",
            SqlVectorizedFixture.LocalGrouped);
    }

    /// <summary>Keeps empty aggregate state distinct from groups eliminated by the outer predicate.</summary>
    /// <param name="where">Outer row selection.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a > 1000")]
    [Arguments("n IS NULL")]
    [Arguments("a IS NULL")]
    public async Task OuterSelectionAndUnmatchedLocalFilters(string where)
    {
        var database = await SqlVectorizedFixture.CreateAsync(SqlVectorizedScan.Capacity);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(*) FILTER (WHERE a > 1000) AS absent, AVG(d) FILTER (WHERE a > 1000) AS missing, "
            + $"COUNT(n) FILTER (WHERE n IS NULL) AS null_count, SUM(n) FILTER (WHERE n IS NULL) AS null_sum FROM t WHERE {where}",
            SqlVectorizedFixture.FilteredLocalAggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT g, COUNT(*) FILTER (WHERE a > 1000) AS absent, SUM(d) FILTER (WHERE a > 1000) AS missing, "
            + $"COUNT(n) FILTER (WHERE n IS NULL) AS null_count FROM t WHERE {where} GROUP BY g ORDER BY g",
            SqlVectorizedFixture.FilteredLocalGrouped);
    }
}
