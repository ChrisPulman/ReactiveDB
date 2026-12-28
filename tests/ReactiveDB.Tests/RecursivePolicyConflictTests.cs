// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation compatibility between recursive anchors and steps.</summary>
public sealed class RecursivePolicyConflictTests
{
    /// <summary>Rejects conflicting policies even when the anchor yields no rows.</summary>
    /// <param name="keyClause">Optional key for the recursive CTE.</param>
    /// <param name="seedPredicate">Predicate controlling whether the anchor yields a row.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "1 = 0")]
    [Arguments("", "1 = 1")]
    [Arguments(" USING KEY (n)", "1 = 0")]
    [Arguments(" USING KEY (n)", "1 = 1")]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ConflictingAnchorAndStepPolicies(string keyClause, string seedPredicate, CancellationToken token)
    {
        var sql = $"WITH RECURSIVE c(v, n){keyClause} AS ("
            + $"SELECT 'A' COLLATE nocase, 0 WHERE {seedPredicate} UNION ALL "
            + "SELECT 'a' COLLATE binary, n + 1 FROM c WHERE n < 1) SELECT v, n FROM c";

        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("Conflicting collations");
    }

    /// <summary>Accepts equivalent composed policies with the components in a different order.</summary>
    /// <param name="keyClause">Optional key for the recursive CTE.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" USING KEY (n)")]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task EquivalentComposedPolicies(string keyClause, CancellationToken token)
    {
        var sql = $"WITH RECURSIVE c(v, n){keyClause} AS ("
            + "SELECT 'É' COLLATE nocase.noaccent, 0 UNION ALL "
            + "SELECT 'e' COLLATE noaccent.nocase, n + 1 FROM c WHERE n < 1) SELECT v, n FROM c ORDER BY n";

        await GroupingAssertions.CheckAsync(sql, [["É", 0], ["e", 1]], token);
    }
}
