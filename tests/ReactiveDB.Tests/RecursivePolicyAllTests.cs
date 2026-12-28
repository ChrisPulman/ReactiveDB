// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation propagation through recursive UNION ALL.</summary>
public sealed class RecursivePolicyAllTests
{
    /// <summary>Retains repeated rows while the recursive predicate uses the seed policy.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecursivePredicateAndDuplicates(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE t(label, depth) AS ("
            + "SELECT 'A' COLLATE nocase, 0 UNION ALL "
            + "SELECT 'a', depth + 1 FROM t WHERE depth < 2 AND label = 'a') "
            + "SELECT label AS renamed, depth FROM t ORDER BY depth";
        const int last = 2;
        await GroupingAssertions.CheckAsync(sql, [["A", 0], ["a", 1], ["a", last]], cancellationToken);
    }

    /// <summary>Uses the seed policy for outer distinct and renamed-column comparisons.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OuterDistinctAndRenamedComparison(CancellationToken cancellationToken)
    {
        const string definition = "WITH RECURSIVE t(label, depth) AS ("
            + "SELECT 'A' COLLATE nocase, 0 UNION ALL "
            + "SELECT 'a', depth + 1 FROM t WHERE depth < 2 AND label = 'a'), "
            + "renamed AS (SELECT label AS value FROM t) ";
        await GroupingAssertions.CheckAsync($"{definition}SELECT DISTINCT value FROM renamed", [["A"]], cancellationToken);
        await GroupingAssertions.CheckAsync($"{definition}SELECT value = 'a' AS matches FROM renamed", [[true], [true], [true]], cancellationToken);
    }
}
