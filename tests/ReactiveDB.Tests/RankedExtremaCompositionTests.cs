// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked minimum and maximum composition with query expressions.</summary>
public sealed class RankedExtremaCompositionTests
{
    /// <summary>Repeated values and nulls within two groups.</summary>
    private const string Source = " FROM (VALUES ('a',3),('a',1),('a',2),('a',NULL),('b',9),('b',7),('b',8)) t(k,v)";

    /// <summary>Filters groups using ranked extrema and sorts by projected scalar aliases.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task HavingAndOrderAliases()
    {
        const int smallest = 7;
        const int largest = 9;
        const string sql = $"SELECT k, min(v,2)[1] AS low, max(v,2)[1] AS high{Source} GROUP BY k HAVING min(v,2)[1] > 2 ORDER BY high DESC";
        await GroupingAssertions.CheckAsync(sql, [["b", smallest, largest]]);
    }

    /// <summary>Orders groups by ranked-list aliases while preserving element order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RankedListAliasesCanBeOrdered()
    {
        const string sql = $"SELECT k, max(v,2) AS ranked{Source} GROUP BY k ORDER BY ranked DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int groupCount = 2;
        const int highest = 9;
        const int next = 8;
        await Assert.That(rows.Length).IsEqualTo(groupCount);
        await Assert.That(rows[0]["k"]).IsEqualTo("b");
        var ranked = (System.Collections.IList)rows[0]["ranked"]!;
        await Assert.That(ranked.Count).IsEqualTo(groupCount);
        await Assert.That(ranked[0]).IsEqualTo(highest);
        await Assert.That(ranked[1]).IsEqualTo(next);
    }

    /// <summary>Uses ranked elements in arithmetic and list scalar functions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NestedExpressionsUseRankedValues()
    {
        const int lowPlusHigh = 4;
        const int secondLow = 2;
        const long count = 2;
        const string sql = $"SELECT min(v,2)[1] + max(v,2)[1] AS combined, coalesce(min(v,2)[2],0) AS second, length(max(v,2)) AS count{Source} WHERE k = 'a'";
        await GroupingAssertions.CheckAsync(sql, [[lowPlusHigh, secondLow, count]]);
    }
}
