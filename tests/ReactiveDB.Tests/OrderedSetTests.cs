// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL ordered-set percentile and mode aggregates.</summary>
public sealed class OrderedSetTests
{
    /// <summary>Expected integer two.</summary>
    private const int Two = 2;

    /// <summary>Expected integer three.</summary>
    private const int Three = 3;

    /// <summary>Expected integer four.</summary>
    private const int Four = 4;

    /// <summary>Expected upper continuous quartile.</summary>
    private const double Upper = 3.25;

    /// <summary>Expected lower continuous quartile.</summary>
    private const double Lower = 1.75;

    /// <summary>Continuous output name.</summary>
    private const string Continuous = "continuous";

    /// <summary>Discrete output name.</summary>
    private const string Discrete = "discrete";

    /// <summary>Checks ascending, descending, and zero-fraction endpoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PercentilesAndEndpoints()
    {
        const string sql = "SELECT percentile_cont(0.25) WITHIN GROUP (ORDER BY v ASC NULLS FIRST) AS continuous, "
            + "percentile_disc(0.5) WITHIN GROUP (ORDER BY v ASC NULLS LAST) AS discrete, "
            + "percentile_cont(0.25) WITHIN GROUP (ORDER BY v DESC) AS descending_cont, "
            + "percentile_disc(0) WITHIN GROUP (ORDER BY v DESC) AS descending_zero "
            + "FROM (VALUES (4),(1),(3),(2),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Continuous]).IsTypeOf<double>();
        await Assert.That(row[Continuous]).IsEqualTo(Lower);
        await Assert.That(row[Discrete]).IsEqualTo(Two);
        await Assert.That(row["descending_cont"]).IsEqualTo(Upper);
        await Assert.That(row["descending_zero"]).IsEqualTo(Four);
    }

    /// <summary>Preserves fraction list order and duplicates under descending ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionLists()
    {
        const string sql = "SELECT percentile_cont([0.75,0,0.75]) WITHIN GROUP (ORDER BY v DESC NULLS LAST) AS continuous, "
            + "percentile_disc([0.75,0,0.75]) WITHIN GROUP (ORDER BY v DESC NULLS FIRST) AS discrete "
            + "FROM (VALUES (1),(2),(3),(4),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var continuous = (IList)row[Continuous]!;
        var discrete = (IList)row[Discrete]!;
        await Assert.That(continuous.Count).IsEqualTo(Three);
        await Assert.That(continuous[0]).IsEqualTo(Lower);
        const double fourDouble = 4.0;
        await Assert.That(continuous[1]).IsEqualTo(fourDouble);
        await Assert.That(continuous[2]).IsEqualTo(Lower);
        await Assert.That(discrete[0]).IsEqualTo(Two);
        await Assert.That(discrete[1]).IsEqualTo(Four);
        await Assert.That(discrete[2]).IsEqualTo(Two);
    }

    /// <summary>Uses the requested ordering to break mode ties while ignoring nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ModeTies()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT mode(v ORDER BY k), mode(v ORDER BY v DESC, k) FROM (VALUES ('a',3), ('b',1),('a',2),('b',4)) t(v,k)",
            [["b", "b"]]);

        const string sql = "SELECT mode() WITHIN GROUP (ORDER BY v ASC NULLS FIRST) AS ascending, "
            + "mode() WITHIN GROUP (ORDER BY v DESC NULLS LAST) AS descending "
            + "FROM (VALUES (3),(1),(3),(1),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["ascending"]).IsEqualTo(1);
        await Assert.That(row["descending"]).IsEqualTo(Three);
    }

    /// <summary>Applies filters within groups and evaluates sort expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsFiltersAndExpressions()
    {
        const string sql = "SELECT g, percentile_cont(0.5) WITHIN GROUP (ORDER BY v * 2 + 1) FILTER (WHERE v > 1) AS continuous, "
            + "percentile_disc(0.75) WITHIN GROUP (ORDER BY v) FILTER (WHERE v > 1) AS discrete "
            + "FROM (VALUES ('a',1),('a',2),('a',2),('a',4),('b',1),('b',3)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const double fiveDouble = 5.0;
        const double sevenDouble = 7.0;
        await Assert.That(rows[0][Continuous]).IsEqualTo(fiveDouble);
        await Assert.That(rows[0][Discrete]).IsEqualTo(Four);
        await Assert.That(rows[1][Continuous]).IsEqualTo(sevenDouble);
        await Assert.That(rows[1][Discrete]).IsEqualTo(Three);
    }

    /// <summary>Leaves quoted text untouched and returns null for empty inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedTextAndEmptyInput()
    {
        const string sql = "SELECT 'mode() WITHIN GROUP (ORDER BY x), value' AS literal, "
            + "percentile_disc(0.5) WITHIN GROUP (ORDER BY v) AS discrete FROM (VALUES (1),(2)) t(v)";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["literal"]).IsEqualTo("mode() WITHIN GROUP (ORDER BY x), value");
        await Assert.That(row[Discrete]).IsEqualTo(1);
        await GroupingAssertions.CheckAsync(
            "SELECT mode('literal) WITHIN GROUP (ORDER BY x)') FROM range(2) t(i)",
            [["literal) WITHIN GROUP (ORDER BY x)"]]);
        const string empty = "SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY i) AS continuous, "
            + "mode() WITHIN GROUP (ORDER BY i) AS frequent FROM range(0) t(i)";
        var emptyRow = await snapshot.QuerySql(empty, CancellationToken.None).SingleAsync();
        await Assert.That(emptyRow[Continuous]).IsNull();
        await Assert.That(emptyRow["frequent"]).IsNull();
    }

    /// <summary>Rejects invalid ordered-set calls and ordering clauses.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT percentile_disc(0.5) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont() WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_disc(0.5,0.75) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT mode(1) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_disc(0.5) WITHIN GROUP (ORDER BY i, i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont(0.5) WITHIN GROUP (ORDER BY i SIDEWAYS) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont(-0.5) WITHIN GROUP (ORDER BY i ASC) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_disc(-0.5) WITHIN GROUP (ORDER BY i DESC) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_disc([0.5,-0.5]) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont(1.1) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_cont(NULL) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    [Arguments("SELECT percentile_disc(i) WITHIN GROUP (ORDER BY i) FROM range(2) t(i)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
