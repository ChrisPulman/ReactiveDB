// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranking and retained current rows with ordered window exclusions.</summary>
public sealed class OrderedRankExcludeTests
{
    /// <summary>Orders retained ties within partitions with nonzero start offsets.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TiesRetainOnlyCurrentPeer()
    {
        const double twoThirds = 2D / 3D;
        const long second = 2;
        const string sql = "SELECT RANK(ORDER BY v) OVER w AS r, ROW_NUMBER(ORDER BY v) OVER w AS n, CUME_DIST(ORDER BY v) OVER w AS c "
            + "FROM (VALUES (1, 'a', 1, 2), (2, 'a', 1, 1), (3, 'a', 2, 1), (4, 'b', 1, 2), (5, 'b', 1, 1), (6, 'b', 2, 1)) t(id, g, k, v) "
            + "WINDOW w AS (PARTITION BY g ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE TIES) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[second, second, 1D], [1L, 1L, 1D], [1L, second, twoThirds], [second, second, 1D], [1L, 1L, 1D], [1L, second, twoThirds]]);
    }

    /// <summary>Excludes the current row when counting smaller keys and handles empty frames.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CurrentRowExcluded()
    {
        const long second = 2;
        const string sql = "SELECT RANK(ORDER BY v) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING EXCLUDE CURRENT ROW) AS r "
            + "FROM (VALUES (1, 1), (2, 3), (3, 0)) t(id, v) ORDER BY id";
        await GroupingAssertions.CheckAsync(sql, [[null], [second], [1L]]);
    }
}
