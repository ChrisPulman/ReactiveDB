// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks argument-ordered ranks against moving peer and value frames.</summary>
public sealed class OrderedRankGroupsTests
{
    /// <summary>Frame containing the current and previous peer groups.</summary>
    private const string GroupFrame = " OVER (ORDER BY id GROUPS BETWEEN 1 PRECEDING AND CURRENT ROW)";

    /// <summary>Frame containing keys within two units preceding the current key.</summary>
    private const string RangeFrame = " OVER (ORDER BY id RANGE BETWEEN 2 PRECEDING AND CURRENT ROW)";

    /// <summary>Ranks by argument values while peer groups enter and leave the frame.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Groups_RankUsesArgumentOrderWithinSlidingFrame()
    {
        const long second = 2;
        const string sql = $"SELECT RANK(ORDER BY v){GroupFrame} AS position FROM (VALUES (1, 30), (1, 10), (2, 20), (3, 20), (4, 5)) t(id, v) ORDER BY id, v";
        await GroupingAssertions.CheckAsync(sql, [[1L], [second], [second], [1L], [1L]]);
    }

    /// <summary>Counts tied argument values and expires keys outside numeric offsets.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Range_RankCountsTiesAndExpiresDistantKeys()
    {
        const long third = 3;
        const long second = 2;
        const string sql = $"SELECT RANK(ORDER BY v){RangeFrame} AS position FROM (VALUES (1, 30), (2, 10), (2, 10), (4, 20), (5, 30), (7, 5)) t(id, v) ORDER BY id, v";
        await GroupingAssertions.CheckAsync(sql, [[1L], [1L], [1L], [third], [second], [1L]]);
    }
}
