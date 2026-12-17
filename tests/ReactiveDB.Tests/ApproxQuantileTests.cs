// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks approximate quantile SQL aggregates.</summary>
public sealed class ApproxQuantileTests
{
    /// <summary>Output alias for a single aggregate.</summary>
    private const string Value = "value";

    /// <summary>Rounded median of one and two.</summary>
    private const int Two = 2;

    /// <summary>Rounded median of negative two and negative one.</summary>
    private const int NegativeTwo = -2;

    /// <summary>Expected median of the filtered group.</summary>
    private const int Three = 3;

    /// <summary>Largest value in the ordered sample.</summary>
    private const int Four = 4;

    /// <summary>Expected floating point median.</summary>
    private const double Midpoint = 1.5;

    /// <summary>Test decimal midpoint.</summary>
    private const decimal DecimalMidpoint = 1.5M;

    /// <summary>Test lower bound.</summary>
    private const long LowerBound = 48_000L;

    /// <summary>Test upper bound.</summary>
    private const long UpperBound = 52_000L;

    /// <summary>Interpolates numeric values and preserves their input types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericTypesAndRounding()
    {
        const string sql = "SELECT list_approx_quantile([1,2],0.5) AS positive, "
            + "list_approx_quantile([-2,-1],0.5) AS negative, "
            + "list_approx_quantile([1.0,2.0],0.5) AS decimal_value, "
            + "list_approx_quantile([CAST(1 AS DOUBLE),CAST(2 AS DOUBLE)],0.5) AS double_value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["positive"]).IsTypeOf<int>();
        await Assert.That(row["positive"]).IsEqualTo(Two);
        await Assert.That(row["negative"]).IsEqualTo(NegativeTwo);
        await Assert.That(row["decimal_value"]).IsTypeOf<decimal>();
        await Assert.That(row["decimal_value"]).IsEqualTo(DecimalMidpoint);
        await Assert.That(row["double_value"]).IsTypeOf<double>();
        await Assert.That(row["double_value"]).IsEqualTo(Midpoint);
    }

    /// <summary>Preserves fraction list order, duplicates and endpoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionListAndEndpoints()
    {
        const string sql = "SELECT approx_quantile(v,[1,0,0.5,1]) AS value FROM (VALUES (1),(2),(3),(4),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IList)row[Value]!;
        await Assert.That(values.Count).IsEqualTo(Four);
        await Assert.That(values[0]).IsEqualTo(Four);
        await Assert.That(values[1]).IsEqualTo(1);
        await Assert.That(values[Two]).IsEqualTo(Three);
        await Assert.That(values[Three]).IsEqualTo(Four);
    }

    /// <summary>Applies grouped filters before calculating each quantile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedAndFiltered()
    {
        const string sql = "SELECT g, approx_quantile(v,0.5) FILTER (WHERE v > 1) "
            + "FROM (VALUES ('a',1),('a',2),('a',4),('b',NULL),('b',3)) t(g,v) GROUP BY g ORDER BY g";
        await GroupingAssertions.CheckAsync(sql, [["a", Three], ["b", Three]]);
    }

    /// <summary>Computes the quantile independently for each moving window.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MovingWindow()
    {
        const string sql = "SELECT approx_quantile(v,0.5) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) "
            + "FROM (VALUES (1,1),(2,3),(3,5)) t(i,v) ORDER BY i";
        await GroupingAssertions.CheckAsync(sql, [[1], [Two], [Four]]);
    }

    /// <summary>Supports list aggregate dispatch and null or empty inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListDispatchAndNullInputs()
    {
        const string sql = "SELECT list_aggregate([1,2,3,4],'approx_quantile',0.5), "
            + "list_approx_quantile([NULL,1,3],0.5), list_approx_quantile([],0.5), "
            + "list_approx_quantile([NULL],0.5), list_approx_quantile(NULL,0.5)";
        await GroupingAssertions.CheckAsync(sql, [[Three, Two, null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT approx_quantile(i,0.5) FROM range(0) t(i)", [[null]]);
        var row = await new Database().Current.QuerySql("SELECT list_approx_quantile([1],[]) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(((IList)row[Value]!).Count).IsEqualTo(0);
    }

    /// <summary>Estimates the median of a large sequence within a bounded error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeSequenceAccuracy()
    {
        const string sql = "SELECT approx_quantile(i,0.5) AS value FROM range(100000) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsTypeOf<long>();
        var value = (long)row[Value]!;
        await Assert.That(value).IsGreaterThanOrEqualTo(LowerBound);
        await Assert.That(value).IsLessThanOrEqualTo(UpperBound);
    }

    /// <summary>Rejects invalid fractions, unsupported inputs and argument counts.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT approx_quantile(1)")]
    [Arguments("SELECT approx_quantile(1,-0.1)")]
    [Arguments("SELECT approx_quantile(1,1.1)")]
    [Arguments("SELECT approx_quantile(1,NULL)")]
    [Arguments("SELECT approx_quantile(1,[0.5,NULL])")]
    [Arguments("SELECT approx_quantile(1,[-0.5,0.5])")]
    [Arguments("SELECT approx_quantile(1,[0.5,1.1])")]
    [Arguments("SELECT approx_quantile(i,i) FROM range(2) t(i)")]
    [Arguments("SELECT approx_quantile('x',0.5)")]
    [Arguments("SELECT list_approx_quantile(['x'],0.5)")]
    [Arguments("SELECT approx_quantile(1,0.5,1)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
