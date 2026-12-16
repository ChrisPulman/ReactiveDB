// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks median and mode SQL reductions.</summary>
public sealed class OrderedStatsTests
{
    /// <summary>Expected integer value two.</summary>
    private const int Two = 2;

    /// <summary>Expected integer value three.</summary>
    private const int Three = 3;

    /// <summary>Expected double value two.</summary>
    private const double TwoDouble = 2.0;

    /// <summary>Expected decimal midpoint.</summary>
    private const decimal TwoDecimal = 2.0M;

    /// <summary>Expected fractional median.</summary>
    private const double Midpoint = 1.5;

    /// <summary>Common result column name.</summary>
    private const string Value = "value";

    /// <summary>Median result column name.</summary>
    private const string Middle = "middle";

    /// <summary>Mode result column name.</summary>
    private const string Frequent = "frequent";

    /// <summary>Computes numeric medians and preserves the requested result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MedianTypes()
    {
        const string sql = "SELECT median(i) AS even_value FROM range(4) t(i)";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["even_value"]).IsTypeOf<double>();
        await Assert.That(row["even_value"]).IsEqualTo(Midpoint);
        const string odd = "SELECT median(i) AS value FROM range(5) t(i)";
        var oddRow = await snapshot.QuerySql(odd, CancellationToken.None).SingleAsync();
        await Assert.That(oddRow[Value]).IsTypeOf<double>();
        await Assert.That(oddRow[Value]).IsEqualTo(TwoDouble);
        const string decimals = "SELECT median(v) AS value FROM (VALUES (1.0), (3.0)) t(v)";
        var decimalRow = await snapshot.QuerySql(decimals, CancellationToken.None).SingleAsync();
        await Assert.That(decimalRow[Value]).IsTypeOf<decimal>();
        await Assert.That(decimalRow[Value]).IsEqualTo(TwoDecimal);
    }

    /// <summary>Chooses the lower middle text value and respects ordering for tied modes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextAndTies()
    {
        const string sql = "SELECT median(v) AS middle, mode(v ORDER BY v ASC) AS first_mode, mode(v ORDER BY v DESC) AS last_mode "
            + "FROM (VALUES ('b'), ('a'), ('b'), ('a'), (NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Middle]).IsEqualTo("a");
        await Assert.That(row["first_mode"]).IsEqualTo("a");
        await Assert.That(row["last_mode"]).IsEqualTo("b");
    }

    /// <summary>Applies distinct, filters and aggregate ordering before reduction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctFilteredOrdered()
    {
        const string sql = "SELECT median(DISTINCT v ORDER BY v DESC) AS med, mode(DISTINCT v ORDER BY v DESC) AS choice, "
            + "median(v) FILTER (WHERE v > 1) AS filtered, mode(v ORDER BY v DESC) FILTER (WHERE v > 1) AS tied "
            + "FROM (VALUES (1), (2), (2), (3), (3), (NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["med"]).IsEqualTo(TwoDouble);
        await Assert.That(row["choice"]).IsEqualTo(Three);
        const double filteredMedian = 2.5;
        await Assert.That(row["filtered"]).IsEqualTo(filteredMedian);
        await Assert.That(row["tied"]).IsEqualTo(Three);
    }

    /// <summary>Evaluates grouped statistics and reductions in HAVING.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsAndHaving()
    {
        const string sql = "SELECT g, median(v) AS middle, mode(v ORDER BY v DESC) AS frequent "
            + "FROM (VALUES ('a',1), ('a',2), ('a',2), ('b',3), ('b',3), ('b',4)) t(g,v) "
            + "GROUP BY g HAVING median(v) > 2 ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        const double threeDouble = 3.0;
        await Assert.That(rows[0][Middle]).IsEqualTo(threeDouble);
        await Assert.That(rows[0][Frequent]).IsEqualTo(Three);
    }

    /// <summary>Applies the same operations to lists and ignores null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListReductions()
    {
        const string sql = "SELECT list_median([1,NULL,2,3]) AS middle, list_mode([2,3,3,2,NULL]) AS frequent, "
            + "list_aggregate([1,2], 'median') AS via_median, list_aggregate(['b','a','b','a'], 'mode') AS via_mode, "
            + "list_median([]) AS empty_median, list_mode([NULL]) AS empty_mode, list_aggregate(NULL, 'median') AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Middle]).IsEqualTo(TwoDouble);
        await Assert.That(row[Frequent]).IsEqualTo(Two);
        await Assert.That(row["via_median"]).IsEqualTo(Midpoint);
        await Assert.That(row["via_mode"]).IsEqualTo("b");
        await Assert.That(row["empty_median"]).IsNull();
        await Assert.That(row["empty_mode"]).IsNull();
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Interpolates temporal and signed inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Temporal()
    {
        const string sql = "SELECT list_median([DATE '2024-02-28',DATE '2024-02-29'])::VARCHAR, "
            + "list_median([TIMESTAMP '2024-02-28 13:00:00', TIMESTAMP '2024-02-28 15:00:00'])::VARCHAR, "
            + "list_median([TIME '12:30',TIME '10:30'])::VARCHAR, list_median([-1,1]), list_median([-2,0])";
        await GroupingAssertions.CheckAsync(sql, [["2024-02-28 12:00:00", "2024-02-28 14:00:00", "11:30:00", 0D, -1D]]);
    }

    /// <summary>Advances a moving median and running mode with late ties.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT i, median(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS m, "
            + "mode(v) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS f "
            + "FROM (VALUES (1,1),(2,2),(3,2),(4,1)) t(i,v) ORDER BY i";
        const int four = 4;
        await GroupingAssertions.CheckAsync(sql, [[1, 1D, 1], [Two, Midpoint, 1], [Three, TwoDouble, Two], [four, Midpoint, 1]]);
    }

    /// <summary>Uses series endpoints without enumerating a large range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Series()
    {
        const string sql = "SELECT mode(i), mode(i ORDER BY i DESC), median(i) FROM range(4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L, (long)Three, Midpoint]]);
    }

    /// <summary>Returns null when a reduction sees no non-null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputs()
    {
        const string sql = "SELECT median(i) AS middle, mode(i) AS frequent FROM range(0) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Middle]).IsNull();
        await Assert.That(row[Frequent]).IsNull();
    }
}
