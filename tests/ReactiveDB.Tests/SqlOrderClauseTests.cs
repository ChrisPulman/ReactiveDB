// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises nested order clauses and validation at bind time.</summary>
public sealed class SqlOrderClauseTests
{
    /// <summary>Checks sort stability, quoted delimiters and nested expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StableOrdering()
    {
        const string sql = "SELECT STRING_AGG(UPPER(v), ' ORDER BY ' ORDER BY COALESCE(k, 1)) AS names,"
            + " FIRST(v ORDER BY k) AS head, LAST(v ORDER BY k) AS tail FROM (VALUES ('c',1), ('a',1), ('b',1)) t(v,k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["names"]).IsEqualTo("C ORDER BY A ORDER BY B");
        await Assert.That(row["head"]).IsEqualTo("c");
        await Assert.That(row["tail"]).IsEqualTo("b");
    }

    /// <summary>Handles null delimiters and order-insensitive aggregates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullDelimiterAndOrderInsensitiveCount()
    {
        const string sql = "SELECT STRING_AGG(i, NULL) AS missing, COUNT(* ORDER BY i DESC) AS n FROM range(1) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["n"]).IsEqualTo(1L);
    }

    /// <summary>Leaves local order syntax inside a standalone reduction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StandaloneOrder()
    {
        const string sql = "SELECT STRING_AGG('x', '' ORDER BY 'one') AS label ORDER BY label";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("x");
    }

    /// <summary>Orders a generated series independently of the output and filters by a hidden ordered call.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedSeriesWithHaving()
    {
        const string sql = "select first(i order by i desc) as high, last(i order by i desc) as low, string_agg(i, '' order by i desc) as digits"
            + " from range(4) t(i) having first(i order by i) = 0";
        const long highest = 3L;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["high"]).IsEqualTo(highest);
        await Assert.That(row["low"]).IsEqualTo(0L);
        await Assert.That(row["digits"]).IsEqualTo("3210");
    }

    /// <summary>Orders sellers by name and chooses the highest sale in a single grouped scan.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedSalesReport()
    {
        const string sql = "SELECT region, FIRST(name ORDER BY amount DESC, name) AS leader,"
            + " STRING_AGG(name, ', ' ORDER BY name) FILTER (amount > 0) AS sellers"
            + " FROM (VALUES ('East', 'Sam', 12), ('East', 'Jo', 8), ('West', 'Lee', 7)) AS sales(region, name, amount)"
            + " GROUP BY region ORDER BY region";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["leader"]).IsEqualTo("Sam");
        await Assert.That(rows[0]["sellers"]).IsEqualTo("Jo, Sam");
        await Assert.That(rows[1]["sellers"]).IsEqualTo("Lee");
    }

    /// <summary>Applies order direction independently of the sign of the series increment.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SeriesEndpoints()
    {
        const long greatest = 11L;
        const string sql = "SELECT FIRST(i ORDER BY i DESC) AS highest, LAST(i ORDER BY i DESC) AS lowest,"
            + " ANY_VALUE(i ORDER BY i ASC) AS smallest, LAST(i ORDER BY i) AS largest FROM range(11, 0, -2) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["highest"]).IsEqualTo(greatest);
        await Assert.That(row["lowest"]).IsEqualTo(1L);
        await Assert.That(row["smallest"]).IsEqualTo(1L);
        await Assert.That(row["largest"]).IsEqualTo(greatest);
    }

    /// <summary>Scans a series when its ordering expression differs from the selected input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ComputedSeriesKey()
    {
        const string sql = "SELECT FIRST(i ORDER BY ABS(i - 1)) AS closest FROM range(5) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["closest"]).IsEqualTo(1L);
    }

    /// <summary>Rejects invalid aggregate ordering and nonconstant delimiters.</summary>
    /// <param name="expression">Invalid aggregate call.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("LIST(DISTINCT CONCAT(i, 'x') ORDER BY CONCAT(i, 'X'))")]
    [Arguments("LIST(i ORDER BY)")]
    [Arguments("LIST(i ORDER BY unknown)")]
    [Arguments("LIST(DISTINCT i ORDER BY i + 1)")]
    [Arguments("STRING_AGG(i, i)")]
    [Arguments("STRING_AGG(i, ',', ':')")]
    [Arguments("LIST(i ORDER BY i, )")]
    [Arguments("LIST(LIST(i ORDER BY i))")]
    public async Task InvalidClause(string expression)
    {
        var sql = $"SELECT {expression} AS output FROM range(3) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
