// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks locally filtered DOUBLE reductions across execution modes.</summary>
public sealed class SqlVectorizedFilterDoubleTests
{
    /// <summary>Group key field.</summary>
    private const string Key = "k";

    /// <summary>Minimum field.</summary>
    private const string Low = "lo";

    /// <summary>Maximum field.</summary>
    private const string High = "hi";

    /// <summary>Filtered reductions with independent predicates and an unfiltered count.</summary>
    private const string Reductions = "COUNT(*) AS n, SUM(d) FILTER (WHERE a > 0) AS s, "
        + "AVG(d) FILTER (WHERE a <= 0) AS mean, MIN(d) FILTER (WHERE d IS NOT NULL) AS lo, "
        + "MAX(d) FILTER (WHERE a IS NULL) AS hi";

    /// <summary>Filtered reductions used by the nonfinite and nullable-group fixture.</summary>
    private const string FiniteReductions = "SUM(d) FILTER (WHERE f = 1) AS s, AVG(d) FILTER (WHERE f = 1) AS mean, "
        + "MIN(d) FILTER (WHERE f = 1) AS lo, MAX(d) FILTER (WHERE f = 1) AS hi";

    /// <summary>Global and grouped filters agree across empty, batch-boundary and multi-batch scans.</summary>
    /// <param name="rows">Number of source rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task FilteredReductionsMatchRowEngine(int rows)
    {
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {Reductions} FROM t", SqlVectorizedFixture.LocalAggregate);
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {Reductions} FROM t WHERE g >= 0", SqlVectorizedFixture.FilteredLocalAggregate);
        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT k, {Reductions} FROM t GROUP BY k", SqlVectorizedFixture.LocalGrouped);
        var filteredGrouped = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT k, {Reductions} FROM t WHERE g >= 0 GROUP BY k", SqlVectorizedFixture.FilteredLocalGrouped);
        await Assert.That(global.StartsWith('!')).IsFalse();
        await Assert.That(filtered.StartsWith('!')).IsFalse();
        await Assert.That(grouped.StartsWith('!')).IsFalse();
        await Assert.That(filteredGrouped.StartsWith('!')).IsFalse();
    }

    /// <summary>Excluded nonfinite rows do not poison sums, and empty selections preserve nullable groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcludedNonfiniteValuesAndNullableGroups()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, d DOUBLE, f INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL,1.5,1), (NULL,2.5,1), (NULL,CAST('Infinity' AS DOUBLE),0), "
            + "(1,NULL,1), (1,CAST('NaN' AS DOUBLE),0), (2,CAST('-Infinity' AS DOUBLE),0), "
            + "(2,1.0000000000000002,1), (2,1.0000000000000004,1)",
            CancellationToken.None);
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {FiniteReductions} FROM t", SqlVectorizedFixture.LocalAggregate);
        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT k, {FiniteReductions} FROM t GROUP BY k", SqlVectorizedFixture.LocalGrouped);
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT k, {FiniteReductions} FROM t WHERE f >= 0 GROUP BY k", SqlVectorizedFixture.FilteredLocalGrouped);
        await Assert.That(global.StartsWith('!')).IsFalse();
        await Assert.That(grouped.StartsWith('!')).IsFalse();
        await Assert.That(filtered.StartsWith('!')).IsFalse();

        var rows = await database.Current.QuerySql($"SELECT k, {FiniteReductions} FROM t GROUP BY k", CancellationToken.None).ToArrayAsync();
        const int last = 2;
        var nullKey = rows[0];
        var empty = rows[1];
        var tied = rows[last];
        await Assert.That(nullKey[Key]).IsNull();
        await Assert.That(empty[Key]).IsEqualTo(1);
        await Assert.That(tied[Key]).IsEqualTo(last);
        const decimal expectedSum = 4M;
        const decimal expectedAverage = 2M;
        const double minimum = 1.5D;
        const double maximum = 2.5D;
        await Assert.That(nullKey["s"]).IsEqualTo(expectedSum);
        await Assert.That(nullKey["mean"]).IsEqualTo(expectedAverage);
        await Assert.That(nullKey[Low]).IsEqualTo(minimum);
        await Assert.That(nullKey[High]).IsEqualTo(maximum);
        await Assert.That(empty["s"]).IsNull();
        await Assert.That(empty["mean"]).IsNull();
        await Assert.That(empty[Low]).IsNull();
        await Assert.That(empty[High]).IsNull();
        var first = Math.BitIncrement(1D);
        var second = Math.BitIncrement(first);
        var firstTieBits = BitConverter.DoubleToInt64Bits(first);
        var high = SqlComparison.Compare(first, second) == 0 ? first : second;
        await Assert.That(BitConverter.DoubleToInt64Bits((double)tied[Low]!)).IsEqualTo(firstTieBits);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)tied[High]!)).IsEqualTo(BitConverter.DoubleToInt64Bits(high));
    }

    /// <summary>Nonfinite extrema remain valid while an included nonfinite sum retains its error behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncludedNonfiniteValuesMatchRowEngine()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, f INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (CAST('NaN' AS DOUBLE),0), (CAST('Infinity' AS DOUBLE),0), (CAST('-Infinity' AS DOUBLE),0), (1,1)", CancellationToken.None);
        var extrema = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT MIN(d) FILTER (WHERE f = 0) AS lo, MAX(d) FILTER (WHERE f = 0) AS hi FROM t",
            SqlVectorizedFixture.LocalAggregate);
        await Assert.That(extrema.StartsWith('!')).IsFalse();
        var sum = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT SUM(d) FILTER (WHERE f = 0) AS s FROM t", SqlVectorizedFixture.LocalAggregate);
        await Assert.That(sum).IsEqualTo("!OverflowException");
    }
}
