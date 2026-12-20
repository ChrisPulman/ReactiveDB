// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped DOUBLE reduction equivalence, null grouping and decimal comparison ties.</summary>
public sealed class SqlVectorizedGroupedDoubleTests
{
    /// <summary>Checks empty inputs, batch boundaries, null keys, zero keys and mixed integer reductions.</summary>
    /// <param name="rows">Number of generated records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task GroupedReductionsMatchRowEngine(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        string[] queries =
        [
            "SELECT k, COUNT(*) AS rows, COUNT(d) AS c, SUM(d) AS s, AVG(d) AS v, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY k",
            "SELECT k, COUNT(d) AS c FROM t GROUP BY k",
            "SELECT k, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY k",
            "SELECT g, SUM(d) AS s, AVG(d) AS v, SUM(a) AS ints, MIN(b) AS lo FROM t GROUP BY g",
        ];
        foreach (var query in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }

        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT k, COUNT(d) AS c, SUM(d) AS s, AVG(d) AS v, MIN(d) AS lo, MAX(d) AS hi FROM t WHERE a > 0 GROUP BY k",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks all-null values and keys, a distinct zero key, and DOUBLE extrema tied in decimal space.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullGroupsAndDecimalTiesMatchRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL), (NULL, NULL), (0, 1.0000000000000002), (0, 1.0000000000000004), (1, NULL), (2, -0.0), (2, 0.0)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT k, COUNT(*) AS rows, COUNT(d) AS c, SUM(d) AS s, AVG(d) AS v, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY k",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            db, "SELECT k, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
    }

    /// <summary>Checks that non-finite sums throw while count-only grouped reductions remain valid.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonFiniteGroupedSumMatchesRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (0, 1), (NULL, CAST('NaN' AS DOUBLE)), (0, 1e300)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db, "SELECT k, SUM(d) AS s FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("!OverflowException");
        var counts = await SqlVectorizedFixture.AssertEquivalentAsync(
            db, "SELECT k, COUNT(d) AS c FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        await Assert.That(counts.StartsWith('!')).IsFalse();
    }
}
