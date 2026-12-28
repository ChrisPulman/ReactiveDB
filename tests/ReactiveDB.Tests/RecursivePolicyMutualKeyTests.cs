// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks comparison policies propagated through keyed recursive cycles.</summary>
public sealed class RecursivePolicyMutualKeyTests
{
    /// <summary>A policy on one anchor reaches the other member through its recursive step.</summary>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PolicyReachesOtherMember(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS ("
            + "SELECT 'A' COLLATE nocase, 0 UNION SELECT id, v + 1 FROM b WHERE v < 2), "
            + "b(id, v) USING KEY (id) AS (SELECT 'a', 0 UNION SELECT id, v + 1 FROM a WHERE v < 2) "
            + "SELECT v FROM b WHERE id = 'A'";
        const int finalValue = 2;
        await GroupingAssertions.CheckAsync(sql, [[finalValue]], token);
    }

    /// <summary>Case variants update a shared key while distinct payloads survive comparison.</summary>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CaseInsensitiveKeysMergeDistinctPayloadUpdates(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS ("
            + "SELECT 'A' COLLATE nocase, 0 UNION SELECT id, v + 1 FROM b WHERE v < 3), "
            + "b(id, v) USING KEY (id) AS (SELECT 'a', 0 UNION SELECT id, v + 1 FROM a WHERE v < 3) "
            + "SELECT 'a' AS member, v FROM a UNION ALL SELECT 'b' AS member, v FROM b ORDER BY member";
        const int finalValue = 3;
        await GroupingAssertions.CheckAsync(sql, [["a", finalValue], ["b", finalValue]], token);
    }
}
