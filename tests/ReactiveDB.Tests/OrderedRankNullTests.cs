// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null placement in ordered window rank arguments.</summary>
public sealed class OrderedRankNullTests
{
    /// <summary>Expected ranks with the null peer group first, in identifier order.</summary>
    private static readonly long[] NullsFirstRanks = [1, 4, 1, 3, 4];

    /// <summary>Expected ranks with the null peer group last, in identifier order.</summary>
    private static readonly long[] NullsLastRanks = [4, 2, 4, 1, 2];

    /// <summary>Orders the full partition independently for each null placement and preserves peer gaps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RankArgumentOrderingPlacesNullPeers()
    {
        const string sql = "SELECT id, RANK(ORDER BY v NULLS FIRST) OVER () AS first_rank, "
            + "RANK(ORDER BY v NULLS LAST) OVER () AS last_rank "
            + "FROM (VALUES (1, NULL), (2, 20), (3, NULL), (4, 10), (5, 20)) t(id, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(NullsFirstRanks.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["first_rank"]).IsEqualTo(NullsFirstRanks[index]);
            await Assert.That(rows[index]["last_rank"]).IsEqualTo(NullsLastRanks[index]);
        }
    }
}
