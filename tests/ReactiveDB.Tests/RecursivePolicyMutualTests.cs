// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation propagation between mutually recursive relations.</summary>
public sealed class RecursivePolicyMutualTests
{
    /// <summary>Deduplicates each member using the policy inherited from another member.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MutualUnionDeduplicatesInheritedPolicy(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(v, n) AS (SELECT 'A' COLLATE nocase, 0 UNION SELECT v, n + 1 FROM b WHERE n < 1), "
            + "b(v, n) AS (SELECT 'a', 0 UNION SELECT v, n + 1 FROM a WHERE n < 1) "
            + "SELECT DISTINCT v FROM b";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Carries a seed policy through three members into step and outer comparisons.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ThreeMembersInheritStepAndOuterPolicy(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(v, n) AS (SELECT 'A' COLLATE nocase, 0 UNION ALL SELECT v, n + 1 FROM c WHERE n < 2 AND v = 'a'), "
            + "b(v, n) AS (SELECT 'A', 0 UNION ALL SELECT v, n + 1 FROM a WHERE n < 2 AND v = 'a'), "
            + "c(v, n) AS (SELECT 'A', 0 UNION ALL SELECT v, n + 1 FROM b WHERE n < 2 AND v = 'a') "
            + "SELECT v = 'a' AS matched, n FROM c ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        const int expectedCount = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That((bool)rows[index]["matched"]!).IsTrue();
            await Assert.That(rows[index]["n"]).IsEqualTo(index);
        }
    }
}
