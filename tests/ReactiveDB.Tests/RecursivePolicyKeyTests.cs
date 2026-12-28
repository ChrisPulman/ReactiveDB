// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation policies in recursive keys projected from row positions.</summary>
public sealed class RecursivePolicyKeyTests
{
    /// <summary>Reordered keys preserve each column's distinct equality policy.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ReorderedCompositeKey(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(a, b, v) USING KEY (b, a) AS ("
            + "SELECT 'A' COLLATE nocase, 'é' COLLATE noaccent, 0 "
            + "UNION ALL SELECT 'a' COLLATE nocase, 'e' COLLATE noaccent, 1 FROM r WHERE v = 0 "
            + "UNION ALL SELECT 'a' COLLATE nocase, 'E' COLLATE noaccent, 1 FROM r WHERE v = 0) "
            + "SELECT a, b, v FROM r ORDER BY b";
        await GroupingAssertions.CheckAsync(sql, [["a", "E", 1], ["a", "e", 1]], token);
    }

    /// <summary>Subset keys use original column policies and retain changed candidate spelling.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task SubsetCompositeKey(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(payload, a, b, v) USING KEY (b, a) AS ("
            + "SELECT 'old', 'A' COLLATE nocase, 'é' COLLATE noaccent, 0 "
            + "UNION ALL SELECT 'new', 'a' COLLATE nocase, 'e' COLLATE noaccent, 1 FROM r WHERE v = 0 "
            + "UNION ALL SELECT 'distinct', 'b' COLLATE nocase, 'e' COLLATE noaccent, 1 FROM r WHERE v = 0) "
            + "SELECT payload, a, b, v FROM r ORDER BY a";
        await GroupingAssertions.CheckAsync(sql, [["new", "a", "e", 1], ["distinct", "b", "e", 1]], token);
    }
}
