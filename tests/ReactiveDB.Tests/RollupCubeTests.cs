// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates grouping levels, keys and totals.</summary>
public sealed class RollupCubeTests
{
    /// <summary>Expected ten units.</summary>
    private const decimal TenUnits = 10M;

    /// <summary>Expected twenty units.</summary>
    private const decimal TwentyUnits = 20M;

    /// <summary>Expected thirty units.</summary>
    private const decimal ThirtyUnits = 30M;

    /// <summary>Expected forty units.</summary>
    private const decimal FortyUnits = 40M;

    /// <summary>Expected sixty units.</summary>
    private const decimal SixtyUnits = 60M;

    /// <summary>Expected all three.</summary>
    private const long AllThree = 7L;

    /// <summary>Expected two.</summary>
    private const long Two = 2L;

    /// <summary>Expected three.</summary>
    private const long Three = 3L;

    /// <summary>Checks rollup subtotals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollupSubtotals()
    {
        const string sql = "SELECT a, b, GROUPING_ID(a, b) AS gid, SUM(v) AS total, COUNT(*) AS n "
            + "FROM (VALUES ('A', 'X', 10), ('A', 'Y', 20), ('B', 'X', 30)) AS t(a, b, v) "
            + "GROUP BY ROLLUP(a,b) ORDER BY gid, a, b";
        object?[][] expected =
        [
            ["A", "X", 0L, TenUnits, 1L],
            ["A", "Y", 0L, TwentyUnits, 1L],
            ["B", "X", 0L, ThirtyUnits, 1L],
            ["A", null, 1L, ThirtyUnits, Two],
            ["B", null, 1L, ThirtyUnits, 1L],
            [null, null, Three, SixtyUnits, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks cube subtotals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CubeSubtotals()
    {
        const string sql = "SELECT a, b, GROUPING_ID(a, b) AS gid, SUM(v) AS total, COUNT(*) AS n "
            + "FROM (VALUES ('A', 'X', 10), ('A', 'Y', 20), ('B', 'X', 30)) AS t(a, b, v) "
            + "GROUP BY CUBE(a,b) ORDER BY gid, a, b";
        object?[][] expected =
        [
            ["A", "X", 0L, TenUnits, 1L],
            ["A", "Y", 0L, TwentyUnits, 1L],
            ["B", "X", 0L, ThirtyUnits, 1L],
            ["A", null, 1L, ThirtyUnits, Two],
            ["B", null, 1L, ThirtyUnits, 1L],
            [null, "X", Two, FortyUnits, Two],
            [null, "Y", Two, TwentyUnits, 1L],
            [null, null, Three, SixtyUnits, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks reverse arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReverseArguments()
    {
        const string sql = "SELECT GROUPING_ID(a,b) AS gid, GROUPING_ID(b,a) AS rev "
            + "FROM (VALUES (1,2)) t(a,b) "
            + "GROUP BY CUBE(a,b) ORDER BY gid";
        object?[][] expected =
        [
            [0L, 0L],
            [1L, Two],
            [Two, 1L],
            [Three, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks mixed keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedKeys()
    {
        const string sql = "SELECT a, b, GROUPING_ID(a, b) AS gid, SUM(v) AS total, COUNT(*) AS n "
            + "FROM (VALUES ('A', 'X', 10), ('A', 'Y', 20), ('B', 'X', 30)) AS t(a, b, v) "
            + "GROUP BY a, ROLLUP(b) ORDER BY gid, a, b";
        object?[][] expected =
        [
            ["A", "X", 0L, TenUnits, 1L],
            ["A", "Y", 0L, TwentyUnits, 1L],
            ["B", "X", 0L, ThirtyUnits, 1L],
            ["A", null, 1L, ThirtyUnits, Two],
            ["B", null, 1L, ThirtyUnits, 1L],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks composite rollup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeRollup()
    {
        const string sql = "SELECT a, b, c, GROUPING_ID(a, b, c) AS gid, SUM(v) AS total "
            + "FROM (VALUES ('A','X','P',10),('A','X','Q',20),('B','X','P',30)) t(a,b,c,v) "
            + "GROUP BY ROLLUP((a,b),c) ORDER BY gid, a, c";
        object?[][] expected =
        [
            ["A", "X", "P", 0L, TenUnits],
            ["A", "X", "Q", 0L, TwentyUnits],
            ["B", "X", "P", 0L, ThirtyUnits],
            ["A", "X", null, 1L, ThirtyUnits],
            ["B", "X", null, 1L, ThirtyUnits],
            [null, null, null, AllThree, SixtyUnits],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks order and limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderAndLimit()
    {
        const string sql = "SELECT a, b, GROUPING_ID(a, b) AS gid, SUM(v) AS total, COUNT(*) AS n "
            + "FROM (VALUES ('A', 'X', 10), ('A', 'Y', 20), ('B', 'X', 30)) AS t(a, b, v) "
            + "GROUP BY ROLLUP(a,b) ORDER BY gid DESC, total DESC LIMIT 2";
        object?[][] expected =
        [
            [null, null, Three, SixtyUnits, Three],
            ["A", null, 1L, ThirtyUnits, Two],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
