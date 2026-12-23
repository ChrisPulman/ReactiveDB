// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks sorted ranked extrema at detail and subtotal grouping levels.</summary>
public sealed class RankedExtremaGroupingSetsTests
{
    /// <summary>Input with duplicate extrema, null values and an all-null group.</summary>
    private const string Source = " FROM (VALUES ('a',9), ('a',1), ('a',1), ('a',NULL), ('b',4), ('b',3), ('c',NULL)) t(g,v) ";

    /// <summary>Minimum extrema for the first group and grand total.</summary>
    private static readonly int[] Smallest = [1, 1];

    /// <summary>Maximum extrema for the first group.</summary>
    private static readonly int[] FirstLargest = [9, 1];

    /// <summary>Minimum extrema for the second group.</summary>
    private static readonly int[] SecondSmallest = [3, 4];

    /// <summary>Maximum extrema for the second group.</summary>
    private static readonly int[] SecondLargest = [4, 3];

    /// <summary>Maximum extrema across all input rows.</summary>
    private static readonly int[] TotalLargest = [9, 4];

    /// <summary>Ranked extrema keep duplicate values and sorted order for every grouping level.</summary>
    /// <param name="grouping">Grouping syntax.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("GROUPING SETS ((g), ())")]
    [Arguments("ROLLUP(g)")]
    public async Task RankedListsAreSortedWithinEachGroupingLevel(string grouping)
    {
        var sql = $"SELECT g, GROUPING(g) AS level_id, MIN(v,2) AS lo, MAX(v,2) AS hi{Source}GROUP BY {grouping} ORDER BY level_id, g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 4;
        const int nullGroup = 2;
        const int totalGroup = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["g"]).IsEqualTo("a");
        await CheckListAsync(rows[0]["lo"], Smallest);
        await CheckListAsync(rows[0]["hi"], FirstLargest);
        await Assert.That(rows[1]["g"]).IsEqualTo("b");
        await CheckListAsync(rows[1]["lo"], SecondSmallest);
        await CheckListAsync(rows[1]["hi"], SecondLargest);
        await Assert.That(rows[nullGroup]["g"]).IsEqualTo("c");
        await Assert.That(rows[nullGroup]["lo"]).IsNull();
        await Assert.That(rows[nullGroup]["hi"]).IsNull();
        await Assert.That(rows[totalGroup]["g"]).IsNull();
        await CheckListAsync(rows[totalGroup]["lo"], Smallest);
        await CheckListAsync(rows[totalGroup]["hi"], TotalLargest);
    }

    /// <summary>An empty grand total emits SQL null for both ranked reductions.</summary>
    /// <param name="grouping">Grouping syntax.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("GROUPING SETS ((g), ())")]
    [Arguments("ROLLUP(g)")]
    public async Task EmptyInputProducesNullGrandTotal(string grouping)
    {
        var sql = $"SELECT MIN(v,2) AS lo, MAX(v,2) AS hi{Source}WHERE FALSE GROUP BY {grouping}";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["lo"]).IsNull();
        await Assert.That(row["hi"]).IsNull();
    }

    /// <summary>Checks collection order and exact integer element types.</summary>
    /// <param name="value">Ranked SQL reduction result.</param>
    /// <param name="expected">Expected ordered values.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckListAsync(object? value, int[] expected)
    {
        var list = (IList)value!;
        await Assert.That(list.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(list[index]).IsEqualTo((object)expected[index]);
        }
    }
}
