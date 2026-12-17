// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks skewness and excess kurtosis.</summary>
public sealed class MomentsTests
{
    /// <summary>Allowed floating-point error.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Expected sample excess kurtosis.</summary>
    private const double Sample = -1.2;

    /// <summary>Expected population excess kurtosis.</summary>
    private const double Population = -1.36;

    /// <summary>Checks symmetric data, list forms and named list aggregation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Symmetric()
    {
        const string sql = "SELECT skewness(i) AS s, kurtosis(i) AS k, kurtosis_pop(i) AS p FROM range(1,5) r(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)row["s"]!) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)row["k"]! - Sample) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)row["p"]! - Population) < Tolerance).IsTrue();
        await GroupingAssertions.CheckAsync("SELECT skewness(i), kurtosis(i), kurtosis_pop(i) FROM range(1) t(i)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT skewness(i), kurtosis(i) FROM range(10000000000,0,-2) t(i)", [[0D, Sample]]);
        const string lists = "SELECT list_skewness([1,2,3,4]) AS s, list_kurtosis([1,2,3,4]) AS k, list_aggregate([1,2,3,4], 'kurtosis_pop') AS p";
        var listRow = await new Database().Current.QuerySql(lists, CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)listRow["s"]!) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)listRow["k"]! - Sample) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)listRow["p"]! - Population) < Tolerance).IsTrue();
    }

    /// <summary>Checks undefined samples, nulls and constant values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Undefined()
    {
        const string sql = "SELECT list_skewness([]), list_kurtosis([]), list_kurtosis_pop([1]), "
            + "list_skewness([1,2]), list_kurtosis([1,2,3]), list_kurtosis_pop([2,2]), "
            + "list_skewness([2,2,2]), list_kurtosis([2,2,2,2]), list_skewness(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null, null, null, null, null, null]]);
    }

    /// <summary>Checks bias corrections, grouped filters and distinct inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Asymmetric()
    {
        const double two = 2;
        const double four = 4;
        const string sql = "SELECT skewness(v) AS s, kurtosis(v) AS k, skewness(DISTINCT v) AS d, "
            + "kurtosis(v) FILTER (WHERE v > 1) AS f FROM (VALUES (1),(1),(1),(2),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)row["s"]! - two) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)row["k"]! - four) < Tolerance).IsTrue();
        await Assert.That(row["d"]).IsNull();
        await Assert.That(row["f"]).IsNull();
    }

    /// <summary>Checks full and sliding window frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const double pairKurtosis = -2;
        const string sql = "SELECT skewness(i) OVER (ORDER BY i ROWS BETWEEN 2 PRECEDING AND CURRENT ROW), "
            + "kurtosis_pop(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[null, null], [null, pairKurtosis], [0D, pairKurtosis]]);
    }

    /// <summary>Rejects nonnumeric inputs and nonfinite results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT list_kurtosis(['x','y'])",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT skewness(v) FROM (VALUES (CAST('Infinity' AS DOUBLE)),(1),(2)) t(v)",
            CancellationToken.None).ToArrayAsync()).Throws<OverflowException>();
    }
}
