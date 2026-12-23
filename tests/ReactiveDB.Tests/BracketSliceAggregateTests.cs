// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bracket slices composed with list aggregates and grouped expressions.</summary>
public sealed class BracketSliceAggregateTests
{
    /// <summary>Groups with deliberately unsorted input and a null aggregate element.</summary>
    private const string Source = " FROM (VALUES ('a',3,30),('a',1,10),('a',2,NULL),('b',2,50),('b',1,40)) t(k,i,v)";

    /// <summary>Slices ordered aggregate output while preserving null elements.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OrderedAggregateSlicePreservesNulls()
    {
        const string sql = $"SELECT list(v ORDER BY i)[1:2] AS sliced{Source} WHERE k = 'a'";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var sliced = (System.Collections.IList)row["sliced"]!;
        const int length = 2;
        const int first = 10;
        await Assert.That(sliced.Count).IsEqualTo(length);
        await Assert.That(sliced[0]).IsEqualTo(first);
        await Assert.That(sliced[1]).IsNull();
    }

    /// <summary>Uses sliced aggregate expressions in HAVING and projection aliases.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task GroupedSliceHavingAndProjection()
    {
        const string sql = $"SELECT k, list(v ORDER BY i)[1:2] AS sliced{Source} GROUP BY k HAVING length(list(v ORDER BY i)[1:2]) = 2 ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int groups = 2;
        const int first = 40;
        const int second = 50;
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["k"]).IsEqualTo("a");
        await Assert.That(rows[1]["k"]).IsEqualTo("b");
        var sliced = (System.Collections.IList)rows[1]["sliced"]!;
        await Assert.That(sliced.Count).IsEqualTo(groups);
        await Assert.That(sliced[0]).IsEqualTo(first);
        await Assert.That(sliced[1]).IsEqualTo(second);
    }

    /// <summary>Allows a derived projection to read and measure sliced grouped lists.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DerivedGroupedSliceCanBeIndexed()
    {
        const string sql = $"SELECT k, sliced[1] AS first, length(sliced) AS n FROM (SELECT k, list(v ORDER BY i)[2:3] AS sliced{Source} GROUP BY k) grouped ORDER BY k";
        const int secondGroupValue = 50;
        const long two = 2;
        await GroupingAssertions.CheckAsync(sql, [["a", null, two], ["b", secondGroupValue, 1L]]);
    }
}
