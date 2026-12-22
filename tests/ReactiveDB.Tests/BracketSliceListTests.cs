// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks one-based inclusive bracket slicing of SQL lists.</summary>
public sealed class BracketSliceListTests
{
    /// <summary>Applies omitted, negative and clipped endpoints with positive and negative steps.</summary>
    /// <param name="slice">Bracket slice syntax.</param>
    /// <param name="expected">Expected elements in order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("[1:2]", "1,2")]
    [Arguments("[:]", "1,2,3,4,5")]
    [Arguments("[2:]", "2,3,4,5")]
    [Arguments("[:-2]", "1,2,3,4")]
    [Arguments("[-3:-1]", "3,4,5")]
    [Arguments("[2:5:2]", "2,4")]
    [Arguments("[4:1:-2]", "4,2")]
    [Arguments("[:-:-1]", "5,4,3,2,1")]
    [Arguments("[2:-:2]", "2,4")]
    [Arguments("[:-:-2]", "5,3,1")]
    [Arguments("[0:3]", "1,2,3")]
    [Arguments("[-99:99]", "1,2,3,4,5")]
    [Arguments("[99:100]", "")]
    [Arguments("[:-99]", "")]
    [Arguments("[2:5:-1]", "")]
    [Arguments("[5:1:2]", "")]
    public async Task LiteralBounds(string slice, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT [1,2,3,4,5]{slice} AS value", CancellationToken.None).SingleAsync();
        var values = (IReadOnlyList<object?>)row["value"]!;
        await Assert.That(string.Join(',', values)).IsEqualTo(expected);
    }

    /// <summary>Evaluates bounds from source columns rather than treating them as constants.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicBounds()
    {
        const string sql = "SELECT v[lo:hi] AS value FROM (VALUES ([1,2,3,4,5],2,4)) t(v,lo,hi)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IReadOnlyList<object?>)row["value"]!;
        await Assert.That(string.Join(',', values)).IsEqualTo("2,3,4");
    }

    /// <summary>Preserves null elements, returns an empty list for empty input and propagates a null list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullAndEmptyLists()
    {
        const int last = 2;
        const int three = 3;
        const string sql = "SELECT [1,NULL,3][:] AS elements, [][:] AS empty_list, (CAST(NULL AS INTEGER[]))[:] AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IReadOnlyList<object?>)row["elements"]!;
        await Assert.That(values.Count).IsEqualTo(three);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[last]).IsEqualTo(three);
        await Assert.That(((IReadOnlyList<object?>)row["empty_list"]!).Count).IsEqualTo(0);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Rejects a zero stride.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ZeroStepFails() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT [1,2,3][1:3:0] AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>();
}
