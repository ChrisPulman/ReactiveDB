// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks per-row bracket slices on lists.</summary>
public sealed class BracketSliceDynamicTests
{
    /// <summary>Name of the sliced result column.</summary>
    private const string Sliced = "sliced";

    /// <summary>Evaluates each bound and arithmetic expression for its own row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BoundsAreEvaluatedPerRow()
    {
        const string sql = "SELECT v[lo:hi] AS sliced, v[lo+1:hi-1] AS inner_slice "
            + "FROM (VALUES ([1,2,3,4,5],1,4),([10,20,30,40,50],2,5)) t(v,lo,hi)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const int twenty = 20;
        const int thirty = 30;
        const int forty = 40;
        const int fifty = 50;
        await Assert.That(rows.Length).IsEqualTo(count);
        await AssertSliceAsync(rows[0][Sliced], [1, two, three, four]);
        await AssertSliceAsync(rows[0]["inner_slice"], [two, three]);
        await AssertSliceAsync(rows[1][Sliced], [twenty, thirty, forty, fifty]);
        await AssertSliceAsync(rows[1]["inner_slice"], [thirty, forty]);
    }

    /// <summary>Explicit null source, start, end, and step propagate independently.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExplicitNullsPropagate()
    {
        const string sql = "SELECT v[lo:hi:step] AS sliced FROM (VALUES "
            + "([1,2,3],1,3,1),(NULL,1,3,1),([1,2,3],NULL,3,1),"
            + "([1,2,3],1,NULL,1),([1,2,3],1,3,NULL)) t(v,lo,hi,step)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 5;
        const int two = 2;
        const int three = 3;
        await Assert.That(rows.Length).IsEqualTo(count);
        await AssertSliceAsync(rows[0][Sliced], [1, two, three]);
        for (var index = 1; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Sliced]).IsNull();
        }
    }

    /// <summary>Omitted bounds follow the direction of a dynamically evaluated step.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OmittedBoundsFollowStepDirection()
    {
        const string sql = "SELECT v[:] AS whole, v[::step] AS stepped, v[:2] AS prefix, v[2:] AS suffix "
            + "FROM (VALUES ([1,2,3,4],1),([1,2,3,4],-1)) t(v,step)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        const int two = 2;
        const int three = 3;
        const int four = 4;
        await Assert.That(rows.Length).IsEqualTo(count);
        await AssertSliceAsync(rows[0]["whole"], [1, two, three, four]);
        await AssertSliceAsync(rows[0]["stepped"], [1, two, three, four]);
        await AssertSliceAsync(rows[1]["stepped"], [four, three, two, 1]);
        await AssertSliceAsync(rows[1]["prefix"], [1, two]);
        await AssertSliceAsync(rows[1]["suffix"], [two, three, four]);
    }

    /// <summary>Checks the length and ordered values of a returned list.</summary>
    /// <param name="value">SQL list value.</param>
    /// <param name="expected">Expected elements.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertSliceAsync(object? value, int[] expected)
    {
        var list = (IList)value!;
        await Assert.That(list.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(list[index]).IsEqualTo(expected[index]);
        }
    }
}
