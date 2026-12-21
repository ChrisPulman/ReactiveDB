// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered global integer reductions across execution paths.</summary>
public sealed class SqlVectorizedFilterIntegerTests
{
    /// <summary>Mixed shared and independent filters, including unfiltered reductions on the same columns.</summary>
    private const string Terms = "COUNT(*) AS all_rows, COUNT(a) AS raw_count, SUM(a) AS raw_sum, "
        + "COUNT(*) FILTER (WHERE a > 0) AS positive_rows, COUNT(a) FILTER (WHERE a > 0) AS positive_count, "
        + "SUM(a) FILTER (WHERE a > 0) AS positive_sum, AVG(a) FILTER (WHERE a > 0) AS positive_avg, "
        + "MIN(a) FILTER (WHERE a > 0) AS positive_min, MAX(a) FILTER (WHERE a > 0) AS positive_max, "
        + "SUM(a) FILTER (WHERE a < 0) AS negative_sum, COUNT(*) FILTER (WHERE a IS NULL) AS null_rows, "
        + "COUNT(b) FILTER (WHERE b < 0) AS negative_big_count, SUM(b) FILTER (WHERE b < 0) AS negative_big_sum, "
        + "AVG(b) FILTER (WHERE b < 0) AS negative_big_avg, MIN(b) FILTER (WHERE b < 0) AS negative_big_min, "
        + "MAX(b) FILTER (WHERE b < 0) AS negative_big_max, COUNT(b) AS raw_big_count";

    /// <summary>Checks expected values for shared, distinct and unfiltered reductions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SeparateFiltersAndRawReductions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL,NULL), (-2,-20), (1,10), (2,20)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t", SqlVectorizedFixture.LocalAggregate);
        await Assert.That(actual.Contains("all_rows=Int64:4;raw_count=Int64:3;raw_sum=Decimal:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(actual.Contains("positive_rows=Int64:2;positive_count=Int64:2;positive_sum=Decimal:3;positive_avg=Decimal:1.5;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(actual.Contains("positive_min=Int32:1;positive_max=Int32:2;negative_sum=Decimal:-2;null_rows=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(actual.Contains("negative_big_count=Int64:1;negative_big_sum=Decimal:-20;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks empty, boundary and multi-batch input with and without an outer filter.</summary>
    /// <param name="rows">Input row count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task GeneratedBatches(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b BIGINT)", CancellationToken.None);
        var count = rows.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i, CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 21) - 10 END, CASE WHEN i % 11 = 0 THEN NULL ELSE (i * 1000) - 1500000 END FROM range({count}) r(i)",
            CancellationToken.None);
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t", SqlVectorizedFixture.LocalAggregate);
        await Assert.That(all.StartsWith('!')).IsFalse();
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t WHERE id >= 2048", SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(*) FILTER (WHERE a > 0) AS n, SUM(a) FILTER (WHERE a > 0) AS s, MIN(b) FILTER (WHERE b < 0) AS lo FROM t WHERE id < 0",
            SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(empty).IsEqualTo("n=Int64:0;s=:;lo=:;\n");
    }
}
