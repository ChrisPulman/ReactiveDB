// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks global reductions over computed numeric inputs.</summary>
public sealed class ComputedReductionGlobalTests
{
    /// <summary>Plan for an unfiltered computed global reduction.</summary>
    private const string ComputedAggregate = "scan, computed input, aggregate";

    /// <summary>Plan for a filtered computed global reduction.</summary>
    private const string FilteredComputedAggregate = "scan, filter, computed input, aggregate";

    /// <summary>Fixture null stride for the integer column.</summary>
    private const int NullStride = 11;

    /// <summary>Row count crossing multiple complete batches.</summary>
    private const int ManyRows = 5000;

    /// <summary>Shared expression and all-null input mixed with ordinary reductions.</summary>
    private const string MixedQuery = "SELECT COUNT(*) AS rows_seen, COUNT(a + 1) AS present, SUM(a + 1) AS total, "
        + "AVG(a + 1) AS average, MIN(a + 1) AS low, MAX(a + 1) AS high, "
        + "COUNT(n + 1) AS missing_count, SUM(n + 1) AS missing_sum, COUNT(a) AS ordinary FROM t";

    /// <summary>Checks expression reuse, null validity and mixed ordinary and computed reductions.</summary>
    /// <param name="count">Number of input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(2049)]
    [Arguments(ManyRows)]
    public async Task MixedReductions_AcrossBatchBoundaries_MatchRowEngine(int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(db, MixedQuery, ComputedAggregate);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(MixedQuery, CancellationToken.None).SingleAsync();
        var present = count - ((count + NullStride - 1) / NullStride);
        await Assert.That(row["rows_seen"]).IsEqualTo((long)count);
        await Assert.That(row["present"]).IsEqualTo((long)present);
        await Assert.That(row["ordinary"]).IsEqualTo((long)present);
        await Assert.That(row["missing_count"]).IsEqualTo(0L);
        await Assert.That(row["missing_sum"]).IsNull();
    }

    /// <summary>Checks arithmetic operators, distinct input and a regular source filter.</summary>
    /// <param name="count">Number of input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(2049)]
    [Arguments(ManyRows)]
    public async Task NumericExpressions_AcrossBatchBoundaries_MatchRowEngine(int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        string[] queries =
        [
            "SELECT COUNT(DISTINCT a % 5) AS distinct_values, SUM(a - 2) AS total, MIN(a * k) AS low, "
                + "MAX(k // 2) AS high, AVG(a / 2) AS average, MIN(d - a) AS mixed_low, MAX(d + a) AS mixed_high FROM t",
            "SELECT COUNT(a + k) AS present, SUM(a * k) AS total, AVG(a / 2) AS average, "
                + "MIN(k - a) AS low, MAX(a % 5) AS high FROM t WHERE k >= 2",
        ];
        foreach (var sql in queries)
        {
            var plan = sql.Contains("WHERE", StringComparison.Ordinal) ? FilteredComputedAggregate : ComputedAggregate;
            var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That((sql, rendered.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }
}
