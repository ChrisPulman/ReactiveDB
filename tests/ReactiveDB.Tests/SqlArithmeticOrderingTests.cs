// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic predicates before full and bounded batch ordering.</summary>
public sealed class SqlArithmeticOrderingTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Filtered full sort with direct projections.</summary>
    private const string Sort = "scan, filter, sort, projection";

    /// <summary>Filtered bounded sort with direct projections.</summary>
    private const string Top = "scan, filter, top n, projection";

    /// <summary>Filtered full sort with arithmetic output.</summary>
    private const string ComputedSort = "scan, filter, sort, computed projection";

    /// <summary>Filtered bounded sort with arithmetic output.</summary>
    private const string ComputedTop = "scan, filter, top n, computed projection";

    /// <summary>Matches row, scalar and vector paths for arithmetic selection and ordering.</summary>
    /// <param name="sql">Ordered query.</param>
    /// <param name="plan">Expected lowering label.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT a, k FROM t WHERE a + 2 > 0 ORDER BY k NULLS FIRST, a DESC", Sort)]
    [Arguments("SELECT a, k FROM t WHERE a + 2 > 0 ORDER BY k NULLS FIRST, a DESC LIMIT 31 OFFSET 17", Top)]
    [Arguments("SELECT a FROM t WHERE a % 3 = 1 ORDER BY a // 7 NULLS LAST", Sort)]
    [Arguments("SELECT a FROM t WHERE a % 3 = 1 ORDER BY a // 7 NULLS LAST LIMIT 19 OFFSET 2040", Top)]
    [Arguments("SELECT a + 1 AS score, k FROM t WHERE a * 2 >= 10 ORDER BY score DESC, k NULLS LAST", ComputedSort)]
    [Arguments("SELECT d / 2 AS score FROM t WHERE d + 1 > 0 ORDER BY score NULLS FIRST LIMIT 23 OFFSET 7", ComputedTop)]
    [Arguments("SELECT a FROM t WHERE a - k > 2 AND a // 2 < 20 ORDER BY k, a LIMIT 0", Top)]
    [Arguments("SELECT a FROM t WHERE a + 1 > 1000 ORDER BY k, a", Sort)]
    public async Task ArithmeticSelectionPreservesOrderedResults(string sql, string plan)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
