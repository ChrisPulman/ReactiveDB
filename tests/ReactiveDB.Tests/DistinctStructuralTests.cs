// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies structural duplicate keys and ordered representatives.</summary>
public sealed class DistinctStructuralTests
{
    /// <summary>Earliest representative label.</summary>
    private const string First = "first";

    /// <summary>Nested NaN payloads and struct null components share keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructNanKeys()
    {
        const string sql = "SELECT DISTINCT ON(k) label FROM (VALUES (struct_pack(a := [NULL, 'NaN'::DOUBLE]),'first'), (struct_pack(a := [NULL, 'NaN'::DOUBLE]),'second')) t(k,label)";
        await GroupingAssertions.CheckAsync(sql, [[First]], CancellationToken.None);
    }

    /// <summary>Nested null slots compare as duplicate components.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedNullKeys()
    {
        const string sql = "SELECT DISTINCT ON(k) label FROM (VALUES ([[NULL,1]],'low',1), ([[NULL,1]],'high',2), ([[NULL,2]],'other',3)) t(k,label,rank) ORDER BY rank DESC";
        await GroupingAssertions.CheckAsync(sql, [["other"], ["high"]], CancellationToken.None);
    }

    /// <summary>Signed zero nested components share a key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SignedZeroKeys()
    {
        const string sql = "SELECT DISTINCT ON(k) label FROM (VALUES ([0.0],'first'), ([-0.0],'second')) t(k,label)";
        await GroupingAssertions.CheckAsync(sql, [[First]], CancellationToken.None);
    }

    /// <summary>Equal sort keys preserve the earliest representative.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedTieKeys()
    {
        const string sql = "SELECT DISTINCT ON(k) label FROM (VALUES ([[NULL,1]],'first',1), ([[NULL,1]],'second',1)) t(k,label,rank) ORDER BY rank";
        await GroupingAssertions.CheckAsync(sql, [[First]], CancellationToken.None);
    }
}
