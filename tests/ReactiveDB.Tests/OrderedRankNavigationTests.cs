// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stable argument-ordered navigation in clipped frames.</summary>
public sealed class OrderedRankNavigationTests
{
    /// <summary>Orders by a secondary key, preserving ties and respecting nulls.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FullFrameNavigation()
    {
        const string sql = "SELECT LAG(v ORDER BY k) OVER w AS p, LEAD(v, 1, 'end' ORDER BY k RESPECT NULLS) OVER w AS n "
            + "FROM (VALUES (1, 2, 'b'), (2, 1, 'a'), (3, 2, NULL), (4, 3, 'd')) t(id,k,v) "
            + "WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [["a", null], [null, "b"], ["b", "d"], [null, "end"]]);
    }

    /// <summary>Skips nulls in either direction without losing the current null's insertion point.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IgnoreNullsAndOffsetExpressions()
    {
        const string sql = "SELECT LAG(v, d, 'start' ORDER BY k IGNORE NULLS) OVER w AS p, LEAD(v, d, 'end' ORDER BY k IGNORE NULLS) OVER w AS n "
            + "FROM (VALUES (1, 2, NULL, 1), (2, 1, 'a', 1), (3, 3, 'c', 1), (4, 4, 'd', 2), (5, 5, NULL, 0), (6, 6, 'f', 0)) t(id,k,v,d) "
            + "WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [["a", "c"], ["start", "c"], ["a", "d"], ["a", "end"], [null, null], ["f", "f"]]);
    }

    /// <summary>Limits neighbors to visible positions and keeps only the current outer peer.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TiesAndPartitionOffsets()
    {
        const string sql = "SELECT LAG(v ORDER BY k) OVER w AS p, LEAD(v ORDER BY k) OVER w AS n "
            + "FROM (VALUES (1, 1, 1, 1, 'x'), (2, 2, 1, 3, 'c'), (3, 2, 1, 1, 'a'), (4, 2, 2, 2, 'b')) t(id,g,tick,k,v) "
            + "WINDOW w AS (PARTITION BY g ORDER BY tick ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE TIES) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[null, null], ["b", null], [null, "b"], ["a", "c"]]);
    }

    /// <summary>Locates a neighbor when the frame excludes the current position.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CurrentExclusionAndClipping()
    {
        const string sql = "SELECT LAG(v ORDER BY v) OVER w AS p, LEAD(v ORDER BY v) OVER w AS n "
            + "FROM (VALUES (1, 'c'), (2, 'a'), (3, 'b')) t(id,v) "
            + "WINDOW w AS (ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE CURRENT ROW) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [["a", null], [null, "b"], ["a", null]]);
    }
}
