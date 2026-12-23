// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinary composite joins with numeric and collated comparison policies.</summary>
public sealed class SqlIndexedCompositeTests
{
    /// <summary>Expected right row 1 identifier.</summary>
    private const long RightId1 = 11L;

    /// <summary>Expected right row 2 identifier.</summary>
    private const long RightId2 = 12L;

    /// <summary>Expected left row 2 identifier.</summary>
    private const long LeftId2 = 2L;

    /// <summary>Expected left row 3 identifier.</summary>
    private const long LeftId3 = 3L;

    /// <summary>Expected left row 4 identifier.</summary>
    private const long LeftId4 = 4L;

    /// <summary>Expected left row 5 identifier.</summary>
    private const long LeftId5 = 5L;

    /// <summary>Matches mixed numeric representations and collated text while retaining duplicate pairs.</summary>
    /// <param name="keys">Order of the shared key columns.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("n, k")]
    [Arguments("k, n")]
    public async Task CompositeUsingPreservesDuplicateMatches(string keys)
    {
        var sql = $"""
            SELECT CAST(l.seq AS BIGINT) AS left_seq, CAST(r.seq AS BIGINT) AS right_seq
            FROM (SELECT CAST(n AS INTEGER) AS n, k COLLATE nocase.noaccent AS k, seq
                  FROM (VALUES (1, 'É', 1), (1, 'E', 2), (2, 'É', 3),
                               (1, NULL, 4), (NULL, 'É', 5)) source(n, k, seq)) l
            JOIN (SELECT CAST(n AS BIGINT) AS n, k, seq
                  FROM (VALUES (1, 'e', 11), (1, 'E', 12), (2, 'x', 13),
                               (1, NULL, 14), (NULL, 'e', 15)) source(n, k, seq)) r
            USING ({keys}) ORDER BY left_seq, right_seq
            """;
        await GroupingAssertions.CheckAsync(sql, [[1L, RightId1], [1L, RightId2], [LeftId2, RightId1], [LeftId2, RightId2]]);
    }

    /// <summary>Preserves unmatched left rows when either component of an ordinary key is null.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositeLeftUsingExcludesPartialNullKeys()
    {
        const string sql = """
            SELECT CAST(l.seq AS BIGINT) AS left_seq, CAST(r.seq AS BIGINT) AS right_seq
            FROM (SELECT CAST(n AS INTEGER) AS n, k COLLATE nocase.noaccent AS k, seq
                  FROM (VALUES (1, 'É', 1), (1, NULL, 2), (NULL, 'É', 3),
                               (NULL, NULL, 4), (2, 'É', 5)) source(n, k, seq)) l
            LEFT JOIN (SELECT CAST(n AS BIGINT) AS n, k, seq
                       FROM (VALUES (1, 'e', 11), (1, 'E', 12), (1, NULL, 13),
                                    (NULL, 'e', 14), (NULL, NULL, 15), (2, 'x', 16)) source(n, k, seq)) r
            USING (n, k) ORDER BY left_seq, right_seq
            """;
        await GroupingAssertions.CheckAsync(sql, [[1L, RightId1], [1L, RightId2], [LeftId2, null], [LeftId3, null], [LeftId4, null], [LeftId5, null]]);
    }
}
