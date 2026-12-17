// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks median absolute deviation across aggregate contexts.</summary>
public sealed class MadTests
{
    /// <summary>Uses the median center and ignores null observations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Numeric()
    {
        await GroupingAssertions.CheckAsync("SELECT mad(x), mad(DISTINCT x), mad(x) FILTER (WHERE x < 10) FROM (VALUES (1),(2),(3),(100),(NULL)) t(x)", [[1D, 1D, 1D]]);
        await GroupingAssertions.CheckAsync("SELECT list_mad([1,2,3,100,NULL]), list_aggregate([1,2,3],'mad'), list_mad([])", [[1D, 1D, null]]);
        await GroupingAssertions.CheckAsync("SELECT mad(i) FROM range(3) t(i)", [[1D]]);
        const int three = 3;
        const int two = 2;
        await GroupingAssertions.CheckAsync("SELECT mad(i) FROM range(6) t(i)", [[(double)three / two]]);
        await GroupingAssertions.CheckAsync("SELECT mad(i) FROM range(7,0,-2) t(i)", [[(double)two]]);
        await GroupingAssertions.CheckAsync("SELECT mad(x) OVER (ORDER BY x ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS v FROM (VALUES (1),(3),(5)) t(x)", [[0D], [1D], [1D]]);
    }

    /// <summary>Preserves decimal precision and handles empty input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DecimalAndEmpty()
    {
        await GroupingAssertions.CheckAsync("SELECT list_mad([1.0,2.0,3.0]), list_mad([NULL]), list_mad([7])", [[1M, null, 0D]]);
        await GroupingAssertions.CheckAsync("SELECT list_mad([9007199254740992,9007199254740993,9007199254740994])", [[1D]]);
        await GroupingAssertions.CheckAsync("SELECT list_mad([(-1)::DOUBLE,1::DOUBLE]), list_mad([-1,1])", [[1D, 1D]]);
        await GroupingAssertions.CheckAsync("SELECT mad(i) FROM range(0) t(i)", [[null]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT list_mad(['x'])", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
