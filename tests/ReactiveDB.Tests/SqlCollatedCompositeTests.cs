// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks composite joins with independently collated keys.</summary>
public sealed class SqlCollatedCompositeTests
{
    /// <summary>Left source with collation policies on separate keys.</summary>
    private const string LeftInput = "(SELECT c COLLATE nocase AS c, a COLLATE noaccent AS a, n, seq "
        + "FROM (VALUES ('Alpha', 'é', 1, 1), ('Alpha', 'é', 2, 2), "
        + "(NULL, 'é', 1, 3), ('Alpha', NULL, 1, 4), ('Alpha', 'é', NULL, 5)) source(c, a, n, seq)) l";

    /// <summary>Right source with duplicates and null keys.</summary>
    private const string RightInput = "(SELECT c, a, n, amount FROM (VALUES "
        + "('alpha', 'e', 1, 10), ('ALPHA', 'e', 1, 11), ('alpha', 'e', 3, 12), "
        + "(NULL, 'e', 1, 13), ('alpha', NULL, 1, 14), ('alpha', 'e', NULL, 15)) source(c, a, n, amount)) r";

    /// <summary>Matches every component, retains duplicates and source spelling, and does not match null keys.</summary>
    /// <param name="join">Natural or explicit join syntax.</param>
    /// <param name="constraint">Explicit list of common key columns, when needed.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("NATURAL LEFT JOIN", "")]
    [Arguments("LEFT JOIN", " USING (c, a, n)")]
    public async Task CompositeLeftJoinUsesEachCollation(string join, string constraint)
    {
        const string original = "Alpha";
        const int unmatchedNumber = 2;
        const int nullCaseSequence = 3;
        const int nullAccentSequence = 4;
        const int nullNumberSequence = 5;
        const int firstAmount = 10;
        const int secondAmount = 11;
        var sql = $"SELECT l.c, l.a, l.n, r.c, r.a, r.n, l.seq, r.amount FROM {LeftInput} {join} {RightInput}{constraint} ORDER BY l.seq, r.amount";
        object?[][] expected =
        [
            [original, "é", 1, "alpha", "e", 1, 1, firstAmount],
            [original, "é", 1, "ALPHA", "e", 1, 1, secondAmount],
            [original, "é", unmatchedNumber, null, null, null, unmatchedNumber, null],
            [null, "é", 1, null, null, null, nullCaseSequence, null],
            [original, null, 1, null, null, null, nullAccentSequence, null],
            [original, "é", null, null, null, null, nullNumberSequence, null],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
