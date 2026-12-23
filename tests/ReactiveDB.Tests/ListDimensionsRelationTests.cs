// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multidimensional subscripts as standalone relations.</summary>
public sealed class ListDimensionsRelationTests
{
    /// <summary>First one-based index.</summary>
    private const long First = 1L;

    /// <summary>Second one-based index.</summary>
    private const long Second = 2L;

    /// <summary>Third one-based index.</summary>
    private const long Third = 3L;

    /// <summary>A two-dimensional relation uses the selected inner extent and preserves ordinality under sorting.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TwoDimensionalOrdinalityAndAliases()
    {
        const string sql = "SELECT s.position, s.ordinal FROM generate_subscripts([[1,2,3],[4,5,6]], 1+1) "
            + "WITH ORDINALITY AS s(position, ordinal) ORDER BY s.position DESC";
        await GroupingAssertions.CheckAsync(sql, [[Third, Third], [Second, Second], [First, First]]);
        await GroupingAssertions.CheckAsync(
            "SELECT generate_subscripts FROM generate_subscripts([[1,2,3],[4,5,6]], 1) ORDER BY generate_subscripts",
            [[First], [Second]]);
    }

    /// <summary>Three-dimensional relations expose each axis with aliased and default output names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThreeDimensionalAxes()
    {
        const string cube = "[[[1,2,3],[4,5,6]],[[7,8,9],[10,11,12]]]";
        await GroupingAssertions.CheckAsync(
            $"SELECT s.i FROM generate_subscripts({cube}, 2) AS s(i) ORDER BY s.i",
            [[First], [Second]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT generate_subscripts, ordinality FROM generate_subscripts({cube}, 2+1) WITH ORDINALITY ORDER BY ordinality",
            [[First, First], [Second, Second], [Third, Third]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT s.i, s.p FROM generate_subscripts({cube}, 1) WITH ORDINALITY AS s(i,p) ORDER BY s.p DESC",
            [[Second, Second], [First, First]]);
    }
}
