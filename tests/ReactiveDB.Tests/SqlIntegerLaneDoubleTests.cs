// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct double keys and mixed keys across scan batches.</summary>
public sealed class SqlIntegerLaneDoubleTests
{
    /// <summary>Row count spanning more than two scan batches.</summary>
    private const int MultipleBatchSize = 4097;

    /// <summary>Expected lowering for an unfiltered distinct projection.</summary>
    private const string DistinctPlan = "scan, distinct, projection";

    /// <summary>Expected lowering for a filtered distinct projection.</summary>
    private const string FilteredDistinctPlan = "scan, filter, distinct, projection";

    /// <summary>Double and mixed distinct keys agree across execution modes and batches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DoubleDistinctKeysMatchAcrossBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(MultipleBatchSize);
        string[] queries =
        [
            "SELECT DISTINCT d FROM t",
            "SELECT DISTINCT a, d FROM t",
            "SELECT DISTINCT d, a FROM t",
            "SELECT DISTINCT s, d, b FROM t",
            "SELECT DISTINCT b, d, s FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, DistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Filtered double and mixed distinct keys agree across execution modes and batches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FilteredDoubleDistinctKeysMatchAcrossBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(MultipleBatchSize);
        string[] queries =
        [
            "SELECT DISTINCT d FROM t WHERE d IS NULL OR d >= 0",
            "SELECT DISTINCT a, d FROM t WHERE a IS NULL OR a < 0",
            "SELECT DISTINCT d, a FROM t WHERE a IS NULL OR a < 0",
            "SELECT DISTINCT s, d, b FROM t WHERE d IS NULL OR d >= 0",
            "SELECT DISTINCT b, d, s FROM t WHERE d IS NULL OR d >= 0",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, FilteredDistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
