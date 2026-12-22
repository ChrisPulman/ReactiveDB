// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema with aggregate-local filters.</summary>
public sealed class RankedExtremaFilterTests
{
    /// <summary>ALL retains duplicates, DISTINCT removes them, and WHERE precedes FILTER.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GlobalFilteredExtrema()
    {
        const int three = 3;
        const int five = 5;
        const string sql = "SELECT (min(ALL v,3) FILTER (WHERE keep = 1))[1], "
            + "(min(ALL v,3) FILTER (WHERE keep = 1))[2], (min(ALL v,3) FILTER (WHERE keep = 1))[3], "
            + "(max(ALL v,3) FILTER (WHERE keep = 1))[1], (max(ALL v,3) FILTER (WHERE keep = 1))[2], "
            + "(max(ALL v,3) FILTER (WHERE keep = 1))[3], (min(DISTINCT v,3) FILTER (WHERE keep = 1))[1], "
            + "(min(DISTINCT v,3) FILTER (WHERE keep = 1))[2], (min(DISTINCT v,3) FILTER (WHERE keep = 1))[3], "
            + "(max(DISTINCT v,3) FILTER (WHERE keep = 1))[1], (max(DISTINCT v,3) FILTER (WHERE keep = 1))[2], "
            + "(max(DISTINCT v,3) FILTER (WHERE keep = 1))[3], "
            + "min(v,3) FILTER (WHERE keep < 0), max(v,3) FILTER (WHERE keep < 0) "
            + "FROM (VALUES (1,1),(1,1),(3,1),(5,1),(5,1),(9,1),(7,0),(NULL,1)) t(v,keep) "
            + "WHERE v < 9 OR v IS NULL";
        await GroupingAssertions.CheckAsync(sql, [[1, 1, three, five, five, three, 1, three, five, five, three, 1, null, null]]);
    }

    /// <summary>Each group retains its own mask and a group with no selected values returns null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupedFilteredExtrema()
    {
        const int three = 3;
        const int two = 2;
        const int four = 4;
        const int five = 5;
        const string sql = "SELECT g, (min(ALL v,2) FILTER (WHERE keep = 1))[1], "
            + "(min(ALL v,2) FILTER (WHERE keep = 1))[2], (max(DISTINCT v,2) FILTER (WHERE keep = 1))[1], "
            + "(max(DISTINCT v,2) FILTER (WHERE keep = 1))[2] "
            + "FROM (VALUES (1,1,1),(1,1,1),(1,3,1),(2,4,1),(2,4,1),(2,5,1),(3,8,0)) t(g,v,keep) "
            + "GROUP BY g ORDER BY g";
        await GroupingAssertions.CheckAsync(sql, [[1, 1, 1, three, 1], [two, four, four, five, four], [three, null, null, null, null]]);
        const string emptySql = "SELECT g, min(v,2) FILTER (WHERE keep = 1), max(v,2) FILTER (WHERE keep = 1) "
            + "FROM (VALUES (3,8,0)) t(g,v,keep) GROUP BY g";
        await GroupingAssertions.CheckAsync(emptySql, [[three, null, null]]);
    }
}
