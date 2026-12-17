// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate-local ordering of higher moments.</summary>
public sealed class OrderedMomentsTests
{
    /// <summary>Distinguishes ascending and descending accumulation at large offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderChangesAccumulation()
    {
        const string sql = "SELECT skewness(v ORDER BY k) AS asc_value, skewness(v ORDER BY k DESC) AS desc_value, skewness(v) AS direct, "
            + "kurtosis(v ORDER BY k) AS sample, kurtosis(v ORDER BY k DESC) AS sample_desc, kurtosis(v) AS sample_direct, "
            + "kurtosis_pop(v ORDER BY k) AS population, kurtosis_pop(v ORDER BY k DESC) AS population_desc, kurtosis_pop(v) AS population_direct "
            + "FROM (VALUES (10000000000000000e0,1),(10000000000000002e0,2),(10000000000000004e0,3),(10000000000000006e0,4)) t(v,k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)row["asc_value"]! - (double)row["direct"]!) <= double.Epsilon).IsTrue();
        await Assert.That(Math.Abs((double)row["sample"]! - (double)row["sample_direct"]!) <= double.Epsilon).IsTrue();
        await Assert.That(Math.Abs((double)row["population"]! - (double)row["population_direct"]!) <= double.Epsilon).IsTrue();
        await Assert.That(Math.Abs((double)row["asc_value"]! - (double)row["desc_value"]!) > double.Epsilon).IsTrue();
        await Assert.That(Math.Abs((double)row["sample"]! - (double)row["sample_desc"]!) > double.Epsilon).IsTrue();
        await Assert.That(Math.Abs((double)row["population"]! - (double)row["population_desc"]!) > double.Epsilon).IsTrue();
    }

    /// <summary>Applies null and sample-size rules after sorting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Undefined()
    {
        const string sql = "SELECT skewness(v ORDER BY k), kurtosis(v ORDER BY k), kurtosis_pop(v ORDER BY k) "
            + "FROM (VALUES (1,1),(NULL,2)) t(v,k)";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null]]);
        const string empty = "SELECT skewness(v ORDER BY k), kurtosis(v ORDER BY k), kurtosis_pop(v ORDER BY k) "
            + "FROM (VALUES (NULL,1)) t(v,k)";
        await GroupingAssertions.CheckAsync(empty, [[null, null, null]]);
    }

    /// <summary>Applies local order within a changing window frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const double pairKurtosis = -2;
        const string sql = "SELECT skewness(i ORDER BY i DESC) OVER (ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW), "
            + "kurtosis_pop(i ORDER BY i DESC) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[null, null], [null, pairKurtosis], [0D, pairKurtosis]]);
    }
}
