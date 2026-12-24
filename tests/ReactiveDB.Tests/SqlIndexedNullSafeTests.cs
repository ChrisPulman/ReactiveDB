// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed null-safe joins through SQL execution.</summary>
public sealed class SqlIndexedNullSafeTests
{
    /// <summary>Reversed keys retain duplicate matches, collation, and both unmatched sides.</summary>
    /// <param name="collateLeft">Whether the left input declares the key collation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReversedFullJoinPreservesCollatedAndNullDuplicates(bool collateLeft)
    {
        var leftKey = collateLeft ? "k COLLATE nocase.noaccent" : "k";
        var rightKey = collateLeft ? "k" : "k COLLATE nocase.noaccent";
        var sql = "SELECT l.id AS left_id, r.id AS right_id FROM "
            + $"(SELECT id, {leftKey} AS k FROM (VALUES (1, NULL), (2, NULL), (3, 'É'), (4, 'left')) source(id, k)) l "
            + $"FULL JOIN (SELECT id, {rightKey} AS k FROM (VALUES (10, NULL), (11, NULL), (12, 'e'), (13, 'E'), (14, 'right')) source(id, k)) r "
            + "ON r.k IS NOT DISTINCT FROM l.k ORDER BY left_id NULLS LAST, right_id NULLS LAST";
        const int firstLeftNull = 1;
        const int secondLeftNull = 2;
        const int leftText = 3;
        const int leftOnly = 4;
        const int firstRightNull = 10;
        const int secondRightNull = 11;
        const int firstRightText = 12;
        const int secondRightText = 13;
        const int rightOnly = 14;
        await GroupingAssertions.CheckAsync(
            sql,
            [
                [firstLeftNull, firstRightNull],
                [firstLeftNull, secondRightNull],
                [secondLeftNull, firstRightNull],
                [secondLeftNull, secondRightNull],
                [leftText, firstRightText],
                [leftText, secondRightText],
                [leftOnly, null],
                [null, rightOnly],
            ]);
    }
}
