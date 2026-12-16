// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL list resizing.</summary>
public sealed class ListResizeTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected long value two.</summary>
    private const long TwoLong = 2L;

    /// <summary>Scalar fill value.</summary>
    private const int Fill = 7;

    /// <summary>Nested fill value.</summary>
    private const int NestedFill = 9;

    /// <summary>Expected count of three elements.</summary>
    private const int Three = 3;

    /// <summary>Expected count of four elements.</summary>
    private const int Four = 4;

    /// <summary>Checks truncation, padding, aliases and nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResizesLists()
    {
        const string sql = "SELECT list_resize([1,2,3], 2) AS shorter, array_resize([1,NULL], 4, 7) AS longer, "
            + "list_resize([1], 3) AS defaults, list_resize([1], 2, NULL) AS explicit_null, "
            + "list_resize([1], NULL) AS empty, list_resize(NULL, 2, 7) AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var shorter = (IList)row["shorter"]!;
        var longer = (IList)row["longer"]!;
        var defaults = (IList)row["defaults"]!;
        await Assert.That(shorter.Count).IsEqualTo(Two);
        await Assert.That(shorter[1]).IsEqualTo(Two);
        await Assert.That(longer.Count).IsEqualTo(Four);
        await Assert.That(longer[1]).IsNull();
        await Assert.That(longer[2]).IsEqualTo(Fill);
        await Assert.That(longer[3]).IsEqualTo(Fill);
        await Assert.That(longer.IsReadOnly).IsTrue();
        await Assert.That(defaults.Count).IsEqualTo(Three);
        await Assert.That(defaults[2]).IsNull();
        await Assert.That(((IList)row["explicit_null"]!)[1]).IsNull();
        await Assert.That(((IList)row["empty"]!).Count).IsEqualTo(0);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Preserves nested lists and evaluates row-dependent inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedAndRowValues()
    {
        const string sql = "SELECT list_resize(items, n, [9]) AS value FROM (VALUES ([[1]], 3), ([[2],[3]], 1)) t(items,n)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var first = (IList)rows[0]["value"]!;
        var second = (IList)rows[1]["value"]!;
        await Assert.That(first.Count).IsEqualTo(Three);
        await Assert.That(((IList)first[0]!)[0]).IsEqualTo(1);
        await Assert.That(((IList)first[1]!)[0]).IsEqualTo(NestedFill);
        await Assert.That(((IList)first[2]!)[0]).IsEqualTo(NestedFill);
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(((IList)second[0]!)[0]).IsEqualTo(Two);
    }

    /// <summary>Rounds decimal and floating point sizes as numeric casts do.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionalSizes()
    {
        const string sql = "SELECT length(list_resize([1,2,3], 1.4)), length(list_resize([1,2,3], 1.5)), "
            + "length(list_resize([1,2,3], 1.499999999999999999)), length(list_resize([1,2,3], 2.5e0)), length(list_resize([1,2,3], 0))";
        await GroupingAssertions.CheckAsync(sql, [[1L, TwoLong, 1L, TwoLong, 0L]]);
    }

    /// <summary>Rejects invalid arity, input and sizes before allocation.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_resize()")]
    [Arguments("list_resize([1])")]
    [Arguments("array_resize([1], 1, 0, 0)")]
    [Arguments("list_resize(1, 2)")]
    [Arguments("list_resize([1], -1)")]
    [Arguments("list_resize([1], 2147483647)")]
    [Arguments("list_resize([1], -1.0)")]
    [Arguments("list_resize([1], 2147483647.0)")]
    [Arguments("list_resize([1], 'no')")]
    public async Task InvalidArguments(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
