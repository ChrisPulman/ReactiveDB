// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate-local filters isolate distinct sets across batches and groups.</summary>
public sealed class SqlVectorizedFilterDistinctTests
{
    /// <summary>Shared c=Int64:0; token.</summary>
    private const string EmptyCount = "c=Int64:0;";

    /// <summary>Different filters on one input retain independent distinct sets alongside an unfiltered reduction.</summary>
    /// <param name="column">Integral, floating, or text input column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments("d")]
    [Arguments("s")]
    public async Task IndependentDistinctSetsAcrossBatches(string column)
    {
        var db = await CreateAsync();
        var projection = $"COUNT(DISTINCT {column}) FILTER (WHERE k = 0) AS first, "
            + $"COUNT(DISTINCT {column}) FILTER (WHERE k = 1) AS second, COUNT(DISTINCT {column}) AS all_values, "
            + "COUNT(*) AS rows";
        (string Sql, string Plan)[] queries =
        [
            ($"SELECT {projection} FROM t", SqlVectorizedFixture.LocalAggregate),
            ($"SELECT {projection} FROM t WHERE id > 100", SqlVectorizedFixture.FilteredLocalAggregate),
            ($"SELECT g, {projection} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped),
            ($"SELECT g, {projection} FROM t WHERE id > 100 GROUP BY g", SqlVectorizedFixture.FilteredLocalGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Empty local selections yield zero without removing groups or leaking unfiltered values.</summary>
    /// <param name="column">Distinct input column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments("d")]
    [Arguments("s")]
    public async Task EmptyFiltersRetainGroupsAndZeroCounts(string column)
    {
        var db = await CreateAsync();
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(DISTINCT {column}) FILTER (WHERE id < 0) AS c FROM t",
            SqlVectorizedFixture.LocalAggregate);
        await Assert.That(global.Trim()).IsEqualTo(EmptyCount);
        const int groupCount = 2;
        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT g, COUNT(DISTINCT {column}) FILTER (WHERE id < 0) AS c, COUNT(*) AS rows FROM t GROUP BY g",
            SqlVectorizedFixture.LocalGrouped);
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(groupCount);
        await Assert.That(grouped).Contains(EmptyCount);
        var nulls = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(DISTINCT {column}) FILTER (WHERE {column} IS NULL) AS c FROM t WHERE id > 100",
            SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(nulls.Trim()).IsEqualTo(EmptyCount);
    }

    /// <summary>Creates repeated nullable values, disjoint local selections and groups spanning batches.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, k INTEGER, g INTEGER, a BIGINT, d DOUBLE, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, i % 3, i % 2, CASE WHEN i % 7 = 0 THEN NULL ELSE i % 9 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 9) * 0.5 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL WHEN i % 3 = 0 THEN '' WHEN i % 3 = 1 THEN 'A' ELSE 'a' END FROM range(5000) r(i)",
            CancellationToken.None);
        return db;
    }
}
