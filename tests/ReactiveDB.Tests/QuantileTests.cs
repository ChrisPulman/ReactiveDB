// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks exact continuous and discrete quantiles.</summary>
public sealed class QuantileTests
{
    /// <summary>Expected integer two.</summary>
    private const int Two = 2;

    /// <summary>Expected integer three.</summary>
    private const int Three = 3;

    /// <summary>Expected integer four.</summary>
    private const int Four = 4;

    /// <summary>Expected continuous midpoint.</summary>
    private const double Midpoint = 2.5;

    /// <summary>Expected upper continuous quartile.</summary>
    private const double Upper = 3.25;

    /// <summary>Expected lower continuous quartile.</summary>
    private const double Lower = 1.75;

    /// <summary>Output value label.</summary>
    private const string Value = "value";

    /// <summary>Continuous result label.</summary>
    private const string Continuous = "continuous";

    /// <summary>Discrete result label.</summary>
    private const string Discrete = "discrete";

    /// <summary>Checks interpolation, discrete selection, aliasing and input result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericAndText()
    {
        const string sql = "SELECT quantile_cont(v, 0.5) AS continuous, quantile_disc(v, 0.5) AS discrete, "
            + "quantile(v, 0.5) AS alias_value FROM (VALUES (4), (1), (3), (2), (NULL)) t(v)";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Continuous]).IsTypeOf<double>();
        await Assert.That(row[Continuous]).IsEqualTo(Midpoint);
        await Assert.That(row[Discrete]).IsTypeOf<int>();
        await Assert.That(row[Discrete]).IsEqualTo(Two);
        await Assert.That(row["alias_value"]).IsEqualTo(Two);
        const string text = "SELECT quantile_disc(v, 0.5) AS value FROM (VALUES ('d'), ('b'), ('a'), ('c')) t(v)";
        var textRow = await snapshot.QuerySql(text, CancellationToken.None).SingleAsync();
        await Assert.That(textRow[Value]).IsEqualTo("b");
    }

    /// <summary>Uses endpoints and descending ranks for negative fractions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundsAndDescending()
    {
        const string sql = "SELECT quantile_cont(v, 0) AS low, quantile_cont(v, 1) AS high, "
            + "quantile_cont(v, -0.25) AS descending_cont, quantile_disc(v, -0.25) AS descending_disc, "
            + "quantile_disc(v, -1) AS descending_end FROM (VALUES (1),(2),(3),(4)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["low"]).IsEqualTo(1.0);
        const double fourDouble = 4.0;
        await Assert.That(row["high"]).IsEqualTo(fourDouble);
        await Assert.That(row["descending_cont"]).IsEqualTo(Upper);
        await Assert.That(row["descending_disc"]).IsEqualTo(Four);
        await Assert.That(row["descending_end"]).IsEqualTo(1);
    }

    /// <summary>Preserves the order and duplicates in a fraction list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionLists()
    {
        const string sql = "SELECT quantile_cont(v, [0.75,0.25,0.75]) AS continuous, quantile_disc(v, [0.75,0.25,0.75]) AS discrete, "
            + "quantile_disc(v, [-0.5,-1]) AS descending FROM (VALUES (1),(2),(3),(4)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var continuous = (IList)row[Continuous]!;
        var discrete = (IList)row[Discrete]!;
        var descending = (IList)row["descending"]!;
        await Assert.That(continuous.Count).IsEqualTo(Three);
        await Assert.That(continuous[0]).IsEqualTo(Upper);
        await Assert.That(continuous[1]).IsEqualTo(Lower);
        await Assert.That(continuous[2]).IsEqualTo(Upper);
        await Assert.That(continuous.IsReadOnly).IsTrue();
        await Assert.That(discrete[0]).IsEqualTo(Three);
        await Assert.That(discrete[1]).IsEqualTo(1);
        await Assert.That(discrete[2]).IsEqualTo(Three);
        await Assert.That(descending[0]).IsEqualTo(Three);
        await Assert.That(descending[1]).IsEqualTo(1);
    }

    /// <summary>Applies grouping, distinct and filters before quantile selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedDistinctAndFiltered()
    {
        const string sql = "SELECT g, quantile_cont(DISTINCT v, 0.5) FILTER (WHERE v > 1) AS value, "
            + "quantile_disc(v, 0.5) AS discrete FROM (VALUES ('a',1), ('a',2), ('a',2), ('a',4), "
            + "('b',NULL), ('b',3)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const double threeDouble = 3.0;
        await Assert.That(rows[0][Value]).IsEqualTo(threeDouble);
        await Assert.That(rows[0][Discrete]).IsEqualTo(Two);
        await Assert.That(rows[1][Value]).IsEqualTo(threeDouble);
        await Assert.That(rows[1][Discrete]).IsEqualTo(Three);
    }

    /// <summary>Recomputes exact quantiles within moving windows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT i, quantile_cont(v, 0.5) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS value, "
            + "quantile_disc(DISTINCT v, 0.5) FILTER (WHERE v > 0) OVER (ORDER BY i) AS discrete "
            + "FROM (VALUES (1,1),(2,3),(3,5)) t(i,v) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Value]).IsEqualTo(1.0);
        const double twoDouble = 2.0;
        const double fourDouble = 4.0;
        await Assert.That(rows[1][Value]).IsEqualTo(twoDouble);
        await Assert.That(rows[2][Value]).IsEqualTo(fourDouble);
        await Assert.That(rows[2][Discrete]).IsEqualTo(Three);
    }

    /// <summary>Interpolates temporal and decimal inputs while discrete selection retains the input type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalAndDecimal()
    {
        const string sql = "SELECT list_quantile_cont([DATE '2024-02-28',DATE '2024-02-29'], 0.5) AS date_value, "
            + "list_quantile_cont([TIME '10:30',TIME '12:30'], 0.5) AS time_value, "
            + "list_quantile_cont([TIMESTAMP '2024-02-28 13:00:00',TIMESTAMP '2024-02-28 15:00:00'], 0.5) AS timestamp_value, "
            + "list_quantile_cont([1.0,3.0], 0.25) AS decimal_value, list_quantile_disc([DATE '2024-02-28',DATE '2024-02-29'], 0.5) AS discrete_date";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["date_value"]).IsEqualTo(new DateTime(2024, 2, 28, 12, 0, 0, DateTimeKind.Unspecified));
        await Assert.That(row["time_value"]).IsEqualTo(TimeOnly.ParseExact("11:30", "HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(row["timestamp_value"]).IsEqualTo(new DateTime(2024, 2, 28, 14, 0, 0, DateTimeKind.Unspecified));
        const decimal decimalQuartile = 1.5M;
        await Assert.That(row["decimal_value"]).IsTypeOf<decimal>();
        await Assert.That(row["decimal_value"]).IsEqualTo(decimalQuartile);
        await Assert.That(row["discrete_date"]).IsEqualTo(DateOnly.ParseExact("2024-02-28", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Tests list aggregate aliases and empty or null inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListAndEmptyInputs()
    {
        const string sql = "SELECT list_aggregate([1,2,3,4], 'quantile_cont', 0.5) AS named, list_quantile_cont([1,2,3,4], 0.5) AS continuous, "
            + "list_quantile_disc([1,2,3,4], 0.5) AS discrete, list_quantile([1,2,3,4], 0.5) AS alias_value, "
            + "list_quantile_cont([], 0.5) AS empty, list_quantile_disc([NULL], [0.25,0.75]) AS all_null, "
            + "list_quantile_cont([1], []) AS no_fractions, "
            + "list_quantile_cont(NULL, 0.5) AS missing";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["named"]).IsEqualTo(Midpoint);
        await Assert.That(row[Continuous]).IsEqualTo(Midpoint);
        await Assert.That(row[Discrete]).IsEqualTo(Two);
        await Assert.That(row["alias_value"]).IsEqualTo(Two);
        await Assert.That(row["empty"]).IsNull();
        await Assert.That(row["all_null"]).IsNull();
        await Assert.That(((IList)row["no_fractions"]!).Count).IsEqualTo(0);
        await Assert.That(row["missing"]).IsNull();
        var empty = await snapshot.QuerySql("SELECT quantile_cont(i, [0.25,0.75]) AS value FROM range(0) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(empty[Value]).IsNull();
    }

    /// <summary>Checks direct integral progression ranks in both directions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Series()
    {
        const string select = "SELECT quantile_cont(i,0.5), quantile_disc(i,0.5), quantile(i,-0.5) FROM ";
        const long low = 2;
        const long high = 3;
        await GroupingAssertions.CheckAsync($"{select}range(1,5) t(i)", [[Midpoint, low, high]]);
        await GroupingAssertions.CheckAsync($"{select}range(4,0,-1) t(i)", [[Midpoint, low, high]]);
        await GroupingAssertions.CheckAsync(
            "SELECT quantile_disc(i,0.5), quantile_cont(i,0.5) FROM range(4,0,-1) t(i) WHERE i >= 1",
            [[low, Midpoint]]);
        await GroupingAssertions.CheckAsync("SELECT list_quantile([NULL,1],0.5)", [[1]]);
    }

    /// <summary>Rejects invalid fractions, nonconstant arguments and unsupported inputs.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT quantile_cont(1)")]
    [Arguments("SELECT quantile_disc(1,1.0000000000000000001)")]
    [Arguments("SELECT list_quantile([1])")]
    [Arguments("SELECT list_aggregate([1],'quantile_cont')")]
    [Arguments("SELECT quantile_disc(1,0.5,0.5)")]
    [Arguments("SELECT quantile_cont(1,1.1)")]
    [Arguments("SELECT quantile_disc(1,-1.1)")]
    [Arguments("SELECT quantile_cont(1,NULL)")]
    [Arguments("SELECT quantile_disc(1,[0.5,NULL])")]
    [Arguments("SELECT quantile_cont(1,[-0.5,0.5])")]
    [Arguments("SELECT quantile_cont(i,i) FROM range(2) t(i)")]
    [Arguments("SELECT quantile_cont(v,0.5) FROM (VALUES ('a'),('b')) t(v)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
