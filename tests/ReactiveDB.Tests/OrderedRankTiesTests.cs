// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranks using function-level ordering within a window frame.</summary>
public sealed class OrderedRankTiesTests
{
    /// <summary>Ranks ties together and leaves a gap before the next distinct value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task SingleOrderKey()
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        const string sql = "SELECT id, RANK(ORDER BY v) OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) "
            + "FROM (VALUES (1,30),(2,10),(3,10),(4,20),(5,30)) t(id,v) ORDER BY id";
        return GroupingAssertions.CheckAsync(sql, [[1, (long)fourth], [second, 1L], [third, 1L], [fourth, (long)third], [fifth, (long)fourth]]);
    }

    /// <summary>Uses every ordering term and its direction when identifying ties.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task MixedOrderKeys()
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        const string sql = "SELECT id, RANK(ORDER BY v ASC, w DESC) OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) "
            + "FROM (VALUES (1,2,1),(2,1,2),(3,1,2),(4,1,1),(5,2,1)) t(id,v,w) ORDER BY id";
        return GroupingAssertions.CheckAsync(sql, [[1, (long)fourth], [second, 1L], [third, 1L], [fourth, (long)third], [fifth, (long)fourth]]);
    }
}
