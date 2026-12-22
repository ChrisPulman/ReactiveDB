// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null-safe full joins with collated keys.</summary>
public sealed class SqlCollatedNullSafeTests
{
    /// <summary>Full join inputs with duplicate null keys and collated text.</summary>
    private const string Source = "SELECT l.id AS left_id, r.id AS right_id FROM "
        + "(SELECT id, k COLLATE nocase AS k FROM (VALUES (1, NULL), (2, NULL), (3, 'A'), (4, 'left')) t(id, k)) l "
        + "FULL JOIN (VALUES (10, NULL), (11, NULL), (12, 'a'), (13, 'right')) r(id, k) ON ";

    /// <summary>Orders result rows deterministically by their source identifiers.</summary>
    private const string Order = " ORDER BY left_id NULLS LAST, right_id NULLS LAST";

    /// <summary>Matches every null pair and case-insensitive keys with reversed operands, preserving unmatched rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReversedNullSafeFullJoinMatchesCollatedKeysAndNulls()
    {
        const string sql = $"{Source}r.k IS NOT DISTINCT FROM l.k{Order}";
        const int leftNullOne = 1;
        const int leftNullTwo = 2;
        const int leftMatch = 3;
        const int leftOnly = 4;
        const int rightNullOne = 10;
        const int rightNullTwo = 11;
        const int rightMatch = 12;
        const int rightOnly = 13;
        await GroupingAssertions.CheckAsync(
            sql,
            [[leftNullOne, rightNullOne], [leftNullOne, rightNullTwo], [leftNullTwo, rightNullOne], [leftNullTwo, rightNullTwo], [leftMatch, rightMatch], [leftOnly, null], [null, rightOnly]]);
    }

    /// <summary>Preserves null rows independently under ordinary equality while matching collated keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReversedEqualityFullJoinLeavesNullsUnmatched()
    {
        const string sql = $"{Source}r.k = l.k{Order}";
        const int leftNullOne = 1;
        const int leftNullTwo = 2;
        const int leftMatch = 3;
        const int leftOnly = 4;
        const int rightNullOne = 10;
        const int rightNullTwo = 11;
        const int rightMatch = 12;
        const int rightOnly = 13;
        await GroupingAssertions.CheckAsync(sql, [[leftNullOne, null], [leftNullTwo, null], [leftMatch, rightMatch], [leftOnly, null], [null, rightNullOne], [null, rightNullTwo], [null, rightOnly]]);
    }
}
