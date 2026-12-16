// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates grouping levels, keys and totals.</summary>
public sealed class GroupingSetTests
{
    /// <summary>Expected two units.</summary>
    private const decimal TwoUnits = 2M;

    /// <summary>Expected three units.</summary>
    private const decimal ThreeUnits = 3M;

    /// <summary>Expected four units.</summary>
    private const decimal FourUnits = 4M;

    /// <summary>Expected five units.</summary>
    private const decimal FiveUnits = 5M;

    /// <summary>Expected nine units.</summary>
    private const decimal NineUnits = 9M;

    /// <summary>Expected two.</summary>
    private const long Two = 2L;

    /// <summary>Expected three.</summary>
    private const long Three = 3L;

    /// <summary>Checks null keys and subtotals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullKeysAndSubtotals()
    {
        const string sql = "SELECT a, b, SUM(v) AS total, COUNT(*) AS n, GROUPING_ID(a, b) AS gid "
            + "FROM (VALUES ('x', NULL, 2), ('x', 'y', 3), (NULL, 'y', 4)) AS t(a, b, v) "
            + "GROUP BY GROUPING SETS ((a, b), (a), ()) ORDER BY gid, a, b";
        object?[][] expected =
        [
            ["x", "y", ThreeUnits, 1L, 0L],
            ["x", null, TwoUnits, 1L, 0L],
            [null, "y", FourUnits, 1L, 0L],
            ["x", null, FiveUnits, Two, 1L],
            [null, null, FourUnits, 1L, 1L],
            [null, null, NineUnits, Three, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks repeated sets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedSets()
    {
        const string sql = "SELECT a, COUNT(*) AS n, GROUPING_ID(a) AS gid "
            + "FROM (VALUES ('x', NULL, 2), ('x', 'y', 3), (NULL, 'y', 4)) AS t(a, b, v) "
            + "GROUP BY GROUPING SETS ((a), (a), ()) ORDER BY gid, a";
        object?[][] expected =
        [
            ["x", Two, 0L],
            ["x", Two, 0L],
            [null, 1L, 0L],
            [null, 1L, 0L],
            [null, Three, 1L],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks empty input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInput()
    {
        const string sql = "SELECT a, b, SUM(v) AS total, COUNT(*) AS n, GROUPING_ID(a, b) AS gid "
            + "FROM (VALUES ('x', NULL, 2), ('x', 'y', 3), (NULL, 'y', 4)) AS t(a, b, v) WHERE v < 0 "
            + "GROUP BY GROUPING SETS ((a, b), (a), ())";
        object?[][] expected =
        [
            [null, null, null, 0L, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks having grand total.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HavingGrandTotal()
    {
        const string sql = "SELECT a, b, SUM(v) AS total, COUNT(*) AS n, GROUPING_ID(a, b) AS gid "
            + "FROM (VALUES ('x', NULL, 2), ('x', 'y', 3), (NULL, 'y', 4)) AS t(a, b, v) "
            + "GROUP BY GROUPING SETS ((a, b), (a), ()) HAVING GROUPING(a) = 1";
        object?[][] expected =
        [
            [null, null, NineUnits, Three, Three],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Checks filtered distinct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredDistinct()
    {
        const string sql = "SELECT a, COUNT(DISTINCT v) FILTER (WHERE v > 1) AS n, GROUPING_ID(a) AS gid "
            + "FROM (VALUES ('x', 1), ('x', 2), ('x', 2), ('y', 2), ('y', 3)) t(a, v) "
            + "GROUP BY GROUPING SETS ((a), ()) ORDER BY gid, a";
        object?[][] expected =
        [
            ["x", 1L, 0L],
            ["y", Two, 0L],
            [null, Two, 1L],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
