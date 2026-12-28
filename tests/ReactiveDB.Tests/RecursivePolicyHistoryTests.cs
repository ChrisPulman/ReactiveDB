// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises comparison policies on accumulated recursive history.</summary>
public sealed class RecursivePolicyHistoryTests
{
    /// <summary>Retains a step policy when filtering accumulated rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task HistoryFilterUsesStepPolicy(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k, n) USING KEY (k) AS (SELECT 'A', 0 UNION ALL "
            + "SELECT 'a' COLLATE nocase, h.n + 1 FROM recurring.r h WHERE h.k = 'a' AND h.n < 1) "
            + "SELECT k, n FROM r";
        await GroupingAssertions.CheckAsync(sql, [["a", 1]], token);
    }

    /// <summary>Retains a step policy in joins against accumulated rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task HistoryJoinUsesStepPolicy(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k, n) USING KEY (k) AS (SELECT 'A', 0 UNION ALL "
            + "SELECT 'a' COLLATE nocase, h.n + 1 FROM recurring.r h "
            + "JOIN (SELECT 'a' AS k) probe ON h.k = probe.k WHERE h.n < 1) SELECT k, n FROM r";
        await GroupingAssertions.CheckAsync(sql, [["a", 1]], token);
    }

    /// <summary>Uses a step-only policy when replacing an accumulated key.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyReplacementUsesStepPolicy(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k, n) USING KEY (k) AS (SELECT 'A', 0 UNION ALL "
            + "SELECT 'a' COLLATE nocase, n + 1 FROM r WHERE n < 1) SELECT k, n FROM r";
        await GroupingAssertions.CheckAsync(sql, [["a", 1]], token);
    }
}
