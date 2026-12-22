// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks per-row numeric RANGE distances and nullable peer groups.</summary>
public sealed class WindowVariableRangeTests
{
    /// <summary>Expected row identifier of 2.</summary>
    private const int Id2 = 2;

    /// <summary>Expected row identifier of 3.</summary>
    private const int Id3 = 3;

    /// <summary>Expected row identifier of 4.</summary>
    private const int Id4 = 4;

    /// <summary>Expected row identifier of 5.</summary>
    private const int Id5 = 5;

    /// <summary>Expected row identifier of 6.</summary>
    private const int Id6 = 6;

    /// <summary>Uses each current row's distances even when adjacent rows are peers.</summary>
    /// <param name="direction">Numeric ordering direction.</param>
    /// <param name="nullPlacement">Explicit null ordering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC", "FIRST")]
    [Arguments("ASC", "LAST")]
    [Arguments("DESC", "FIRST")]
    [Arguments("DESC", "LAST")]
    public Task CurrentRowDistances(string direction, string nullPlacement)
    {
        const long one = 1L;
        const long two = 2L;
        const long three = 3L;
        var sql = $"""
            SELECT id,
                count(*) OVER (ORDER BY k {direction} NULLS {nullPlacement} RANGE BETWEEN l PRECEDING AND r FOLLOWING) AS total,
                count(*) OVER (ORDER BY k {direction} NULLS {nullPlacement} RANGE l PRECEDING) AS prior
            FROM (VALUES
                (1, 1, 0, 0),
                (2, 3, 0, 3),
                (3, 3, 2, 0),
                (4, 6, 3, 0),
                (5, CAST(NULL AS INTEGER), 0, 0),
                (6, CAST(NULL AS INTEGER), 9, 9)) t(id,k,l,r)
            ORDER BY id
            """;
        object?[][] ascending = [[1, one, one], [Id2, three, two], [Id3, three, three], [Id4, three, three], [Id5, two, two], [Id6, two, two]];
        object?[][] descending = [[1, one, one], [Id2, three, two], [Id3, two, two], [Id4, one, one], [Id5, two, two], [Id6, two, two]];
        var expected = direction == "ASC" ? ascending : descending;
        return GroupingAssertions.CheckAsync(sql, expected);
    }
}
