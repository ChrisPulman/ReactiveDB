// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed-width groups at the exact limits of decimal and wide integer storage.</summary>
public sealed class NumericBoundaryTests
{
    /// <summary>Expected multiplicity of a cross-width pair.</summary>
    private const long Pair = 2;

    /// <summary>Adjacent values stay separate even when conversion to double would merge them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalLimit()
    {
        var high = (Int128)decimal.MaxValue;
        const double rounded = (double)decimal.MaxValue;
        await CheckAsync([decimal.MaxValue, high, rounded, high + 1], [Pair, Pair]);
        await CheckAsync([-rounded, -high - 1, decimal.MinValue, -high], [Pair, Pair]);
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        object[] unsorted = [rounded, decimal.MaxValue, -high, -rounded];
        var sorted = await unsorted.ToAsyncEnumerable().QuerySql("SELECT v FROM inputs ORDER BY v", columns).ToArrayAsync();
        await Assert.That(sorted[0]["v"]).IsEqualTo(-rounded);
        await Assert.That(sorted[1]["v"]).IsEqualTo(-high);
        await Assert.That(sorted[^1]["v"]).IsEqualTo(rounded);
    }

    /// <summary>Tests both signs at the first double above the largest signed wide integer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideLimit()
    {
        var boundary = -(double)Int128.MinValue;
        await CheckAsync([Int128.MaxValue, boundary, Int128.MinValue, -boundary, double.NegativeInfinity, double.PositiveInfinity], [1, Pair, 1, 1, 1]);
    }

    /// <summary>Deduplicates large floating keys in scalar and paired reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctReductions()
    {
        const double large = 1e300;
        const double average = 5e299;
        const string sql = "SELECT weighted_avg(DISTINCT v,w), fsum(DISTINCT v) FROM (VALUES (1e300,1),(1e300,1),(0e0,1)) t(v,w)";
        await GroupingAssertions.CheckAsync(sql, [[average, large]]);
    }

    /// <summary>Checks the ordered population of each group.</summary>
    /// <param name="values">Mixed numeric input.</param>
    /// <param name="counts">Expected counts in ascending key order.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(object[] values, long[] counts)
    {
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var rows = await values.ToAsyncEnumerable().QuerySql("SELECT v, COUNT(*) AS n FROM inputs GROUP BY v ORDER BY v", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(counts.Length);
        for (var index = 0; index < counts.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
        }
    }
}
