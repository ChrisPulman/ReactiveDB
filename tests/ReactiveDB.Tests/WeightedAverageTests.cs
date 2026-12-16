// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks weighted average reductions.</summary>
public sealed class WeightedAverageTests
{
    /// <summary>Three as a double.</summary>
    private const double Three = 3;

    /// <summary>Five as a double.</summary>
    private const double Five = 5;

    /// <summary>Thirteen as a double.</summary>
    private const double Thirteen = 13;

    /// <summary>Nineteen as a double.</summary>
    private const double Nineteen = 19;

    /// <summary>Seven as a double.</summary>
    private const double Seven = 7;

    /// <summary>Three complete input pairs.</summary>
    private const uint ThreePairs = 3;

    /// <summary>Result column name.</summary>
    private const string Result = "result";

    /// <summary>Nonfinite weights and a following finite value.</summary>
    private static readonly double[] InfiniteWeights = [double.PositiveInfinity, 1];

    /// <summary>Finite weights whose sum overflows.</summary>
    private static readonly double[] LargeWeights = [1e308, 1e308];

    /// <summary>Checks aliases, null pairs, distinct inputs and shared paired statistics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grouped()
    {
        const double weighted = 2.5;
        const string sql = "SELECT weighted_avg(v,w), wavg(v,w), regr_count(v,w), arg_min(v,w), weighted_avg(DISTINCT v,w), "
            + "weighted_avg(v,w) FILTER (WHERE v > 1) FROM (VALUES (1,1),(3,3),(3,3),(NULL,5),(6,NULL)) t(v,w)";
        await GroupingAssertions.CheckAsync(sql, [[Nineteen / Seven, Nineteen / Seven, ThreePairs, 1, weighted, Three]]);
        await GroupingAssertions.CheckAsync("SELECT weighted_avg(v,w) FROM (VALUES (NULL,1),(1,NULL)) t(v,w)", [[null]]);
        await GroupingAssertions.CheckAsync("SELECT weighted_avg(i,i) FROM range(0) t(i)", [[null]]);
    }

    /// <summary>Checks zero and canceling weights.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroWeights()
    {
        const string sql = "SELECT weighted_avg(v,w) AS result FROM (VALUES (1,0),(2,0)) t(v,w)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(double.IsNaN((double)row[Result]!)).IsTrue();
        const string infinite = "SELECT weighted_avg(v,w) AS result FROM (VALUES (2,1),(1,-1)) t(v,w)";
        var second = await new Database().Current.QuerySql(infinite, CancellationToken.None).SingleAsync();
        await Assert.That(double.IsPositiveInfinity((double)second[Result]!)).IsTrue();
    }

    /// <summary>Preserves IEEE behavior when a term or sum becomes infinite.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InfiniteWeightsArePropagated()
    {
        var columns = new Dictionary<string, Func<double, object?>> { ["v"] = static _ => 1D, ["w"] = static value => value };
        foreach (var values in new[] { InfiniteWeights, LargeWeights })
        {
            var row = await values.ToAsyncEnumerable().QuerySql("SELECT weighted_avg(v,w) AS result FROM inputs", columns).SingleAsync();
            await Assert.That(double.IsNaN((double)row[Result]!)).IsTrue();
        }
    }

    /// <summary>Checks wide integers and cancellation-sensitive summation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Precision()
    {
        const string wide = "SELECT weighted_avg(CAST('100000000000000000000000000000000' AS HUGEINT),CAST(2 AS HUGEINT))";
        await GroupingAssertions.CheckAsync(wide, [[1e32]]);
        const string cancellation = "SELECT weighted_avg(v,w) FROM (VALUES (10000000000000000,1),(1,1),(-10000000000000000,1)) t(v,w)";
        await GroupingAssertions.CheckAsync(cancellation, [[1D / Three]]);
    }

    /// <summary>Checks running and excluded window frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Window()
    {
        const string sql = "SELECT weighted_avg(i,i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "wavg(i,i) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[1D, null], [Five / Three, 1D], [Thirteen / Five, Five / Three]]);
    }

    /// <summary>Applies aggregate-local ordering before summing and respects distinct pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LocalOrdering()
    {
        const double weighted = 2.5;
        const string source = " FROM (VALUES (CAST('1e308' AS DOUBLE),1,2),(CAST('1e308' AS DOUBLE),1,3),"
            + "(CAST('-1e308' AS DOUBLE),1,1),(NULL,1,0)) t(v,w,k)";
        const string sql = "SELECT weighted_avg(v,w ORDER BY k) AS ordered, wavg(v,w ORDER BY k DESC) AS reversed, "
            + "wavg(v,w ORDER BY k) FILTER (WHERE k > 1) AS filtered";
        var row = await new Database().Current.QuerySql(sql + source, CancellationToken.None).SingleAsync();
        await Assert.That((double)row["ordered"]!).IsEqualTo(1e308 / Three);
        await Assert.That(double.IsPositiveInfinity((double)row["reversed"]!)).IsTrue();
        await Assert.That(double.IsPositiveInfinity((double)row["filtered"]!)).IsTrue();
        const string deduplicated = "SELECT wavg(DISTINCT v,w ORDER BY v) FROM (VALUES (1,1),(1,1),(3,3)) t(v,w)";
        await GroupingAssertions.CheckAsync(deduplicated, [[weighted]]);
    }

    /// <summary>Reorders each changing window frame using the aggregate order keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedWindow()
    {
        const string sql = "SELECT wavg(i,i ORDER BY i DESC) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[1D], [Five / Three], [Thirteen / Five]]);
    }

    /// <summary>Rejects invalid argument counts and nonnumeric values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT weighted_avg(1)", "SELECT wavg('a',1)", "SELECT weighted_avg(1,'a')", "SELECT wavg(1,2,3)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
