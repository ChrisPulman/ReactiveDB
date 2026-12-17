// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks sampled discrete quantiles in aggregate and list contexts.</summary>
public sealed class ReservoirQuantileTests
{
    /// <summary>Selected output alias.</summary>
    private const string Value = "value";

    /// <summary>Expected second observation.</summary>
    private const int Two = 2;

    /// <summary>Expected third observation.</summary>
    private const int Three = 3;

    /// <summary>Expected fourth observation.</summary>
    private const int Four = 4;

    /// <summary>Checks typed streams and validates arguments before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedStream()
    {
        const decimal median = 0.5M;
        var rows = new[] { Three, 1, Two }.ToAsyncEnumerable();
        var token = CancellationToken.None;
        await Assert.That(await rows.ReservoirQuantileAsync(median, Three, token)).IsEqualTo(Two);
        await Assert.That(await AsyncEnumerable.Empty<int>().ReservoirQuantileAsync(median, Three, token)).IsNull();
        await Assert.That(async () => await rows.ReservoirQuantileAsync(median, 0, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await rows.ReservoirQuantileAsync(-1M, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await rows.ReservoirQuantileAsync(Two, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await rows.ReservoirQuantileAsync(median, Three, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Checks default median, endpoint ranks, null removal and result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericRanksAndTypes()
    {
        const string sql = "SELECT reservoir_quantile(v) AS median, reservoir_quantile(v,0) AS low, "
            + "reservoir_quantile(v,1) AS high, reservoir_quantile(v,0.75,10) AS upper "
            + "FROM (VALUES (4),(1),(3),(2),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["median"]).IsTypeOf<int>();
        await Assert.That(row["median"]).IsEqualTo(Two);
        await Assert.That(row["low"]).IsEqualTo(1);
        await Assert.That(row["high"]).IsEqualTo(Four);
        await Assert.That(row["upper"]).IsEqualTo(Three);

        var decimalRow = await new Database().Current.QuerySql("SELECT list_reservoir_quantile([1.0,2.0,3.0],0.5) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(decimalRow[Value]).IsTypeOf<decimal>();
        await Assert.That(decimalRow[Value]).IsEqualTo((decimal)Two);
    }

    /// <summary>Preserves fraction-list order and duplicates using floor ranks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionLists()
    {
        const string sql = "SELECT reservoir_quantile(v,[0.75,0,1,0.75],10) AS value "
            + "FROM (VALUES (4),(1),(3),(2),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IList)row[Value]!;
        await Assert.That(values.Count).IsEqualTo(Four);
        await Assert.That(values[0]).IsEqualTo(Three);
        await Assert.That(values[1]).IsEqualTo(1);
        await Assert.That(values[2]).IsEqualTo(Four);
        await Assert.That(values[3]).IsEqualTo(Three);
    }

    /// <summary>Applies grouping, distinct and filters before sampling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedDistinctAndFiltered()
    {
        const string sql = "SELECT g, reservoir_quantile(DISTINCT v,0.5,10) FILTER (WHERE v > 1) "
            + "FROM (VALUES ('a',1),('a',2),('a',2),('a',4),('b',NULL),('b',3)) t(g,v) GROUP BY g ORDER BY g";
        await GroupingAssertions.CheckAsync(sql, [["a", Two], ["b", Three]]);
    }

    /// <summary>Recomputes the reservoir for each moving window.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT reservoir_quantile(v,0.5,10) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) "
            + "FROM (VALUES (1,1),(2,3),(3,5)) t(i,v) ORDER BY i";
        await GroupingAssertions.CheckAsync(sql, [[1], [1], [Three]]);
    }

    /// <summary>Supports list aliases, optional arguments and empty inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListAndEmptyInputs()
    {
        const string sql = "SELECT list_reservoir_quantile([1,2,3]), list_aggregate([1,2,3],'reservoir_quantile'), "
            + "list_reservoir_quantile([4,NULL,1,3,2],0.75,10), "
            + "list_aggregate([4,1,3,2],'reservoir_quantile',0.5,10), "
            + "list_reservoir_quantile([],0.5), list_reservoir_quantile([NULL],0.5), "
            + "list_reservoir_quantile(NULL,0.5)";
        await GroupingAssertions.CheckAsync(sql, [[Two, Two, Three, Two, null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT reservoir_quantile(i,0.5) FROM range(0) t(i)", [[null]]);

        var row = await new Database().Current.QuerySql("SELECT list_reservoir_quantile([1],[]) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(((IList)row[Value]!).Count).IsEqualTo(0);
    }

    /// <summary>Returns an observed value when the direct series exceeds the reservoir size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeriesLargerThanSample()
    {
        const string sql = "SELECT reservoir_quantile(i,0.5,7) AS value FROM range(1000) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsTypeOf<long>();
        var value = (long)row[Value]!;
        await Assert.That(value).IsGreaterThanOrEqualTo(0L);
        const long limit = 1000;
        await Assert.That(value).IsLessThan(limit);
    }

    /// <summary>Rejects invalid fractions, sample sizes, inputs and argument counts.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT reservoir_quantile()")]
    [Arguments("SELECT list_reservoir_quantile()")]
    [Arguments("SELECT reservoir_quantile(1,-0.1)")]
    [Arguments("SELECT reservoir_quantile(1,1.1)")]
    [Arguments("SELECT reservoir_quantile(1,NULL)")]
    [Arguments("SELECT reservoir_quantile(1,[0.5,NULL])")]
    [Arguments("SELECT reservoir_quantile(1,[0.5,1.1])")]
    [Arguments("SELECT reservoir_quantile(i,i) FROM range(2) t(i)")]
    [Arguments("SELECT reservoir_quantile(1,0.5,0)")]
    [Arguments("SELECT reservoir_quantile(1,0.5,-1)")]
    [Arguments("SELECT reservoir_quantile(1,0.5,1.5)")]
    [Arguments("SELECT reservoir_quantile(1,0.5,NULL)")]
    [Arguments("SELECT reservoir_quantile(i,0.5,i) FROM range(2) t(i)")]
    [Arguments("SELECT reservoir_quantile('x',0.5)")]
    [Arguments("SELECT list_reservoir_quantile(['x'],0.5)")]
    [Arguments("SELECT reservoir_quantile(1,0.5,10,20)")]
    [Arguments("SELECT list_reservoir_quantile([1],0.5,10,20)")]
    [Arguments("SELECT list_aggregate([1],'reservoir_quantile',0.5,10,20)")]
    [Arguments("SELECT list_aggregate(['a'],'string_agg',',',';')")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
