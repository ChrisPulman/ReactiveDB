// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unordered distinct keys combining text and integer lanes across scan batches.</summary>
public sealed class SqlIntegerLaneTextMixedTests
{
    /// <summary>Size spanning more than two scan batches.</summary>
    private const int MultipleBatchSize = 4097;

    /// <summary>Expected lowering for an unfiltered distinct projection.</summary>
    private const string DistinctPlan = "scan, distinct, projection";

    /// <summary>Expected lowering for a filtered distinct projection.</summary>
    private const string FilteredDistinctPlan = "scan, filter, distinct, projection";

    /// <summary>Mixed keys match the row engine in either projection order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedTextAndIntegerDistinctKeysMatchAcrossBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(MultipleBatchSize);
        string[] queries =
        [
            "SELECT DISTINCT s, a, b, k FROM t",
            "SELECT DISTINCT k, b, a, s FROM t",
            "SELECT DISTINCT s, a FROM t",
            "SELECT DISTINCT a, s FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, DistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Filtering mixed keys preserves equivalence across scan batches in either projection order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredMixedTextAndIntegerDistinctKeysMatchAcrossBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(MultipleBatchSize);
        string[] queries =
        [
            "SELECT DISTINCT s, a, b, k FROM t WHERE k IS NULL OR k >= 3",
            "SELECT DISTINCT k, b, a, s FROM t WHERE k IS NULL OR k >= 3",
            "SELECT DISTINCT s, a FROM t WHERE a IS NULL OR a < 0",
            "SELECT DISTINCT a, s FROM t WHERE a IS NULL OR a < 0",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, FilteredDistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
