// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered ranking over changing row-dependent frame bounds.</summary>
public sealed class OrderedRankBoundsTests
{
    /// <summary>Checks frames that shrink and then expand backwards across discarded rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SlidingFramesRestoreEarlierRows()
    {
        const long first = 1;
        const long second = 2;
        const long third = 3;
        const long fifth = 5;
        const string sql = "SELECT rank(ORDER BY v) OVER (ORDER BY id ROWS n PRECEDING) AS r, "
            + "row_number(ORDER BY v) OVER (ORDER BY id ROWS n PRECEDING) AS rn "
            + "FROM (VALUES (1,30,0),(2,10,0),(3,20,2),(4,20,3),(5,40,4),(6,15,1)) t(id,v,n) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[first, first], [first, first], [second, second], [second, third], [fifth, fifth], [first, first]]);
    }

    /// <summary>Checks descending argument ordering when a frame expands backwards.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DescendingFramesRestoreEarlierRows()
    {
        const long first = 1;
        const long second = 2;
        const long third = 3;
        const string sql = "SELECT rank(ORDER BY v DESC) OVER (ORDER BY id ROWS n PRECEDING) AS r, "
            + "row_number(ORDER BY v DESC) OVER (ORDER BY id ROWS n PRECEDING) AS rn "
            + "FROM (VALUES (1,30,0),(2,10,0),(3,20,2),(4,20,3),(5,40,4),(6,15,1)) t(id,v,n) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[first, first], [first, first], [second, second], [second, third], [first, first], [second, second]]);
    }
}
