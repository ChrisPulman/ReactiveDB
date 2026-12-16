// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests simplified dynamic PIVOT queries.</summary>
public sealed class PivotDynamicTests
{
    /// <summary>Two units.</summary>
    private const decimal TwoUnits = 2M;

    /// <summary>Three units.</summary>
    private const decimal ThreeUnits = 3M;

    /// <summary>Four units.</summary>
    private const decimal FourUnits = 4M;

    /// <summary>Five units.</summary>
    private const decimal FiveUnits = 5M;

    /// <summary>Nine units.</summary>
    private const decimal NineUnits = 9M;

    /// <summary>Two rows.</summary>
    private const long Two = 2L;

    /// <summary>Aggregates each category for each explicitly grouped region.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitGroupingSumsCategories()
    {
        const string sql = "PIVOT (VALUES ('east', 'a', 2), ('east', 'a', 3), ('west', 'b', 4)) "
            + "t(region, category, n) ON category USING SUM(n) GROUP BY region ORDER BY region";
        object?[][] expected = [["east", FiveUnits, null], ["west", null, FourUnits]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Uses count when the USING clause is omitted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultMeasureCountsRows()
    {
        const string sql = "PIVOT (VALUES ('east', 'a'), ('east', 'a'), ('west', 'b')) "
            + "t(region, category) ON category GROUP BY region ORDER BY region";
        object?[][] expected = [["east", Two, 0L], ["west", 0L, 1L]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Infers group keys from columns unused by the axis or measure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImplicitGroupingRetainsRegion()
    {
        const string sql = "PIVOT (VALUES ('east', 'a', 2), ('east', 'b', 3), ('west', 'a', 4)) "
            + "t(region, category, n) ON category USING SUM(n) ORDER BY region";
        object?[][] expected = [["east", TwoUnits, ThreeUnits], ["west", FourUnits, null]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Evaluates each aliased measure for every category.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleAliasedMeasures()
    {
        const string sql = "PIVOT (VALUES ('east', 'a', 2), ('east', 'a', 3), ('west', 'b', 4)) "
            + "t(region, category, n) ON category USING SUM(n) AS total, COUNT(*) AS tally GROUP BY region ORDER BY region";
        object?[][] expected = [["east", FiveUnits, Two, null, 0L], ["west", null, 0L, FourUnits, 1L]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Produces columns for the Cartesian product of axis values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleAxesProduceCartesianColumns()
    {
        const string sql = "PIVOT (VALUES ('east', 'a', 'x', 2), ('east', 'b', 'y', 3), ('west', 'a', 'y', 4)) "
            + "t(region, category, period, n) ON category, period USING SUM(n) GROUP BY region ORDER BY region";
        object?[][] expected = [["east", TwoUnits, null, null, ThreeUnits], ["west", null, FourUnits, null, null]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Combines the entire input when no grouping columns remain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoGroupKeysProducesOneRow()
    {
        const string sql = "PIVOT (VALUES ('a', 2), ('a', 3), ('b', 4), ('b', 5)) "
            + "t(category, n) ON category USING SUM(n)";
        object?[][] expected = [[FiveUnits, NineUnits]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
