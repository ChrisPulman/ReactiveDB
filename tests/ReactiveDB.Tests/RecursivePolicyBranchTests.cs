// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compound anchors and recursive terms with positional policies.</summary>
public sealed class RecursivePolicyBranchTests
{
    /// <summary>Both steps consume the same prior generation, including both anchor rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MultipleAnchorsAndBranches(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k,n) AS ("
            + "SELECT 'A' COLLATE nocase AS k, 0 AS n UNION ALL SELECT 'B' AS k, 0 AS n "
            + "UNION ALL SELECT 'C' AS k, 1 AS n FROM r WHERE n = 0 AND k = 'a' "
            + "UNION ALL SELECT 'D' AS k, 1 AS n FROM r WHERE n = 0 AND k = 'b') "
            + "SELECT k, n FROM r ORDER BY k";
        await GroupingAssertions.CheckAsync(sql, [["A", 0], ["B", 0], ["C", 1], ["D", 1]], token);
    }

    /// <summary>Detects conflicting policies passed across a cycle even without input rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyMutualConflict()
    {
        const string sql = "WITH RECURSIVE a(k) AS (SELECT 'A' COLLATE nocase WHERE FALSE UNION SELECT k FROM b), "
            + "b(k) AS (SELECT 'B' COLLATE binary WHERE FALSE UNION SELECT k FROM a) SELECT k FROM a";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>().WithMessage("Conflicting collations.");
    }
}
