// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate-local comparisons between nullable columns across execution paths.</summary>
public sealed class SqlVectorPairAggregateTests
{
    /// <summary>Reductions sharing one selection alongside independent and unfiltered reductions.</summary>
    private const string Terms = "COUNT(*) AS rows, COUNT(*) FILTER (WHERE a > k) AS greater_rows, "
        + "COUNT(a) FILTER (WHERE a > k) AS greater_count, SUM(a) FILTER (WHERE a > k) AS greater_sum, "
        + "COUNT(DISTINCT a) FILTER (WHERE a > k) AS greater_distinct, "
        + "COUNT(*) FILTER (WHERE a <= k) AS other_rows, COUNT(*) FILTER (WHERE k < a) AS reversed_rows, "
        + "COUNT(*) FILTER (WHERE a = k) AS equal_rows, COUNT(*) FILTER (WHERE a <> k) AS unequal_rows";

    /// <summary>Checks null comparisons and duplicate values against independently calculated results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedSelectionsExcludeNullsAndKeepDistinctValues()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, k INTEGER, g INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (3, 1, 0), (3, 1, 0), (1, 1, 0), (0, 2, 1), (NULL, 1, 1), (2, NULL, 1), (NULL, NULL, 1)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t", SqlVectorizedFixture.LocalAggregate);
        const string expected = "rows=Int64:7;greater_rows=Int64:2;greater_count=Int64:2;greater_sum=Decimal:6;"
            + "greater_distinct=Int64:1;other_rows=Int64:2;reversed_rows=Int64:2;equal_rows=Int64:1;unequal_rows=Int64:3;\n";
        await Assert.That(result).IsEqualTo(expected);

        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT g, {Terms} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped);
        string[] expectedGroups =
        [
            "g=Int32:0;rows=Int64:3;greater_rows=Int64:2;greater_count=Int64:2;greater_sum=Decimal:6;greater_distinct=Int64:1;other_rows=Int64:1;reversed_rows=Int64:2;equal_rows=Int64:1;unequal_rows=Int64:2;",
            "g=Int32:1;rows=Int64:4;greater_rows=Int64:0;greater_count=Int64:0;greater_sum=:;greater_distinct=Int64:0;other_rows=Int64:1;reversed_rows=Int64:0;equal_rows=Int64:0;unequal_rows=Int64:1;",
        ];
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expectedGroups);
    }

    /// <summary>Checks pair filters across empty, short, and multi-batch scans with optional outer predicates.</summary>
    /// <param name="rows">Number of generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(4099)]
    public async Task PairSelectionsAcrossBatches(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        const string mixedTerms = $"{Terms}, COUNT(*) FILTER (WHERE a < b) AS mixed_width, COUNT(*) FILTER (WHERE d >= a) AS mixed_numeric, COUNT(*) FILTER (WHERE n = a) AS null_pairs";
        (string Sql, string Plan)[] queries =
        [
            ($"SELECT {mixedTerms} FROM t", SqlVectorizedFixture.LocalAggregate),
            ($"SELECT {mixedTerms} FROM t WHERE g = 1 OR a IS NULL", SqlVectorizedFixture.FilteredLocalAggregate),
            ($"SELECT g, {mixedTerms} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped),
            ($"SELECT g, {mixedTerms} FROM t WHERE g = 1 OR a IS NULL GROUP BY g", SqlVectorizedFixture.FilteredLocalGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
