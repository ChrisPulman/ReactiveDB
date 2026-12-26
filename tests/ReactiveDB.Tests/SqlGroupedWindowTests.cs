// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Windows consume completed groups after HAVING and before QUALIFY and pagination.</summary>
public sealed class SqlGroupedWindowTests
{
    /// <summary>Second grouping key.</summary>
    private const int SecondKey = 2;

    /// <summary>Ranks aggregate values and accumulates them with an explicit frame.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task WindowsUseCompletedGroups()
    {
        const int groups = 2;
        const decimal firstTotal = 5;
        const decimal runningTotal = 9;
        const string sql = "SELECT g, SUM(v) AS total, ROW_NUMBER() OVER (ORDER BY SUM(v) DESC) AS place,"
            + " SUM(SUM(v)) OVER (ORDER BY g ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS running"
            + " FROM (VALUES (1, 2), (1, 3), (2, 4), (3, 1)) t(g, v) GROUP BY g HAVING total > 1 QUALIFY place <= 2 ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["g"]).IsEqualTo(1);
        await Assert.That(rows[0]["total"]).IsEqualTo(firstTotal);
        await Assert.That(rows[0]["place"]).IsEqualTo(1L);
        await Assert.That(rows[0]["running"]).IsEqualTo(firstTotal);
        await Assert.That(rows[1]["running"]).IsEqualTo(runningTotal);
    }

    /// <summary>Nested aggregates create a global group even without GROUP BY.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task NestedAggregateCreatesGlobalGroup()
    {
        const decimal inputCount = 3;
        var rows = await new Database().Current.QuerySql("SELECT SUM(COUNT(*)) OVER () AS n FROM range(3) t(i)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(inputCount);
    }

    /// <summary>Empty input emits no keyed groups and one global count.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task EmptyInputRespectsGrouping()
    {
        var database = new Database();
        var keyed = await database.Current.QuerySql("SELECT i, ROW_NUMBER() OVER () AS n FROM range(0) t(i) GROUP BY i", CancellationToken.None).ToArrayAsync();
        var global = await database.Current.QuerySql("SELECT COUNT(*) AS c, ROW_NUMBER() OVER () AS n FROM range(0) t(i)", CancellationToken.None).ToArrayAsync();
        await Assert.That(keyed.Length).IsEqualTo(0);
        await Assert.That(global.Length).IsEqualTo(1);
        await Assert.That(global[0]["c"]).IsEqualTo(0L);
        await Assert.That(global[0]["n"]).IsEqualTo(1L);
    }

    /// <summary>Named windows, hidden aggregate ordering and filtered operands share grouped values.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task NamedWindowsAndFilteredAggregates()
    {
        const decimal filteredTotal = 6;
        const string sql = "SELECT g AS key, SUM(SUM(v) FILTER (WHERE v > 1)) OVER w AS n"
            + " FROM (VALUES (1, 1), (1, 2), (2, 4)) t(g, v) GROUP BY key"
            + " WINDOW w AS (ORDER BY g ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) ORDER BY SUM(v) DESC LIMIT 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["key"]).IsEqualTo(SecondKey);
        await Assert.That(rows[0]["n"]).IsEqualTo(filteredTotal);
    }

    /// <summary>Grouping sets finish before one window ranks their output rows.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task GroupingSetsProduceWindowRows()
    {
        const int groupCount = 3;
        const string sql = "SELECT g, COUNT(*) AS c, ROW_NUMBER() OVER (ORDER BY g NULLS LAST) AS n FROM (VALUES (1), (1), (2)) t(g) GROUP BY GROUPING SETS ((g), ()) ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(groupCount);
        await Assert.That(rows[2]["g"]).IsNull();
        await Assert.That(rows[2]["c"]).IsEqualTo((long)groupCount);
        await Assert.That(rows[2]["n"]).IsEqualTo((long)groupCount);
    }

    /// <summary>Group aliases, ordinals, implicit keys and distinct outputs compose with windows.</summary>
    /// <param name="group">Equivalent grouping clause.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("g")]
    [Arguments("key")]
    [Arguments("1")]
    [Arguments("ALL")]
    public async Task GroupKeysResolveBeforePrivateOperands(string group)
    {
        var sql = $"SELECT DISTINCT g AS key, ROW_NUMBER() OVER (ORDER BY g) AS n FROM (VALUES (1), (1), (2)) t(g) GROUP BY {group} ORDER BY n LIMIT 1 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["key"]).IsEqualTo(SecondKey);
        await Assert.That(rows[0]["n"]).IsEqualTo((long)SecondKey);
    }

    /// <summary>Ungrouped references remain invalid and the same database remains usable.</summary>
    /// <param name="sql">Invalid grouped window statement.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("SELECT v, ROW_NUMBER() OVER () FROM (VALUES (1, 2)) t(g, v) GROUP BY g")]
    [Arguments("SELECT ROW_NUMBER() OVER (ORDER BY v) FROM (VALUES (1, 2)) t(g, v) GROUP BY g")]
    [Arguments("SELECT SUM(SUM(missing)) OVER () FROM range(1) t(i)")]
    [Arguments("SELECT g, ROW_NUMBER() OVER () AS n FROM (VALUES (1)) t(g) GROUP BY 0")]
    public async Task RejectsInvalidGroupedWindow(string sql)
    {
        var database = new Database();
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<Exception>();
        var rows = await database.Current.QuerySql("SELECT ROW_NUMBER() OVER () AS n FROM range(1) t(i) GROUP BY i", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
    }
}
