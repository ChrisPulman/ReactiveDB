// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks inclusive one-based slices across window projection boundaries.</summary>
public sealed class BracketSliceWindowTests
{
    /// <summary>Number of retained outer rows.</summary>
    private const int ResultCount = 3;

    /// <summary>Second input value.</summary>
    private const int SecondValue = 2;

    /// <summary>Third input value.</summary>
    private const int ThirdValue = 3;

    /// <summary>Window list projection label.</summary>
    private const string PartsColumn = "parts";

    /// <summary>First cumulative slice length.</summary>
    private const decimal FirstTotal = 2M;

    /// <summary>Second cumulative slice length.</summary>
    private const decimal SecondTotal = 3M;

    /// <summary>Final cumulative slice length.</summary>
    private const decimal FinalTotal = 5M;

    /// <summary>Outer slicing reads immutable window list snapshots.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OuterProjectionSlicesWindowList()
    {
        const string sql = "SELECT items[2:3] AS part FROM (SELECT id, LIST(id) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS items "
            + "FROM (VALUES (1),(2),(3),(4)) t(id)) w WHERE id >= 2 ORDER BY id";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ResultCount);
        var first = (IList)rows[0]["part"]!;
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo((object)SecondValue);
        for (var index = 1; index < rows.Length; index++)
        {
            var list = (IList)rows[index]["part"]!;
            const int expectedElements = 2;
            await Assert.That(list.Count).IsEqualTo(expectedElements);
            await Assert.That(list[0]).IsEqualTo((object)SecondValue);
            await Assert.That(list[1]).IsEqualTo((object)ThirdValue);
        }

        var repeated = await query.ToArrayAsync();
        await Assert.That(((IList)repeated[0]["part"]!).Count).IsEqualTo(1);
    }

    /// <summary>Window reductions evaluate per-row bounds before aggregating slices.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WindowAggregatesUseDynamicSliceBounds()
    {
        const string sql = "SELECT id, SUM(LENGTH(s[lo:hi])) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS total "
            + "FROM (VALUES (1,'abcd',2,3),(2,'abcd',1,1),(3,'abcd',3,4)) t(id,s,lo,hi) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[1, FirstTotal], [SecondValue, SecondTotal], [ThirdValue, FinalTotal]]);
    }

    /// <summary>List windows retain the exact dynamic slice from each frame member.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WindowListsRetainDynamicSlices()
    {
        const string sql = "SELECT LIST(s[lo:hi]) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS parts "
            + "FROM (VALUES (1,'abcd',2,3),(2,'abcd',1,1),(3,'abcd',3,4)) t(id,s,lo,hi) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ResultCount);
        var first = (IList)rows[0][PartsColumn]!;
        var second = (IList)rows[1][PartsColumn]!;
        var third = (IList)rows[SecondValue][PartsColumn]!;
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo("bc");
        await Assert.That(second.Count).IsEqualTo(SecondValue);
        await Assert.That(second[0]).IsEqualTo("bc");
        await Assert.That(second[1]).IsEqualTo("a");
        await Assert.That(third.Count).IsEqualTo(SecondValue);
        await Assert.That(third[0]).IsEqualTo("a");
        await Assert.That(third[1]).IsEqualTo("cd");
    }
}
