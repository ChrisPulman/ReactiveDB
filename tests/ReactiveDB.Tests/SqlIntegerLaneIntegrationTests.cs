// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unordered distinct nullable integer keys across scan lane boundaries.</summary>
public sealed class SqlIntegerLaneIntegrationTests
{
    /// <summary>Empty scan size.</summary>
    private const int EmptySize = 0;

    /// <summary>Single-row scan size.</summary>
    private const int SingleSize = 1;

    /// <summary>Size immediately before a scan batch boundary.</summary>
    private const int BeforeBoundarySize = 2047;

    /// <summary>Size at a scan batch boundary.</summary>
    private const int BoundarySize = 2048;

    /// <summary>Size immediately after a scan batch boundary.</summary>
    private const int AfterBoundarySize = 2049;

    /// <summary>Size spanning more than two scan batches.</summary>
    private const int MultipleBatchSize = 4097;

    /// <summary>Expected lowering for unfiltered distinct projection.</summary>
    private const string DistinctPlan = "scan, distinct, projection";

    /// <summary>Expected lowering for filtered distinct projection.</summary>
    private const string FilteredDistinctPlan = "scan, filter, distinct, projection";

    /// <summary>Checks single, paired and wider nullable integral distinct keys.</summary>
    /// <param name="rows">Number of generated input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(EmptySize)]
    [Arguments(SingleSize)]
    [Arguments(BeforeBoundarySize)]
    [Arguments(BoundarySize)]
    [Arguments(AfterBoundarySize)]
    [Arguments(MultipleBatchSize)]
    public async Task DirectDistinctKeys(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        string[] queries =
        [
            "SELECT DISTINCT a FROM t",
            "SELECT DISTINCT b FROM t",
            "SELECT DISTINCT n FROM t",
            "SELECT DISTINCT a, b FROM t",
            "SELECT DISTINCT k, n FROM t",
            "SELECT DISTINCT a, k, n FROM t",
            "SELECT DISTINCT b, a, k, n FROM t",
        ];
        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, DistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Checks filtering and pagination preserve first-seen distinct integral key order.</summary>
    /// <param name="rows">Number of generated input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(EmptySize)]
    [Arguments(SingleSize)]
    [Arguments(BeforeBoundarySize)]
    [Arguments(BoundarySize)]
    [Arguments(AfterBoundarySize)]
    [Arguments(MultipleBatchSize)]
    public async Task FilteredDistinctKeysWithPagination(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        string[] queries =
        [
            "SELECT DISTINCT a FROM t WHERE k IS NULL OR k >= 3 LIMIT 7 OFFSET 2",
            "SELECT DISTINCT b FROM t WHERE a IS NULL OR a < 0 LIMIT 9 OFFSET 1",
            "SELECT DISTINCT a, k FROM t WHERE a IS NULL OR a >= 0 LIMIT 11 OFFSET 3",
            "SELECT DISTINCT b, n FROM t WHERE k IS NOT NULL LIMIT 5 OFFSET 2",
            "SELECT DISTINCT a, k, n FROM t WHERE k IS NULL OR k < 5 LIMIT 13 OFFSET 4",
            "SELECT DISTINCT b, a, k, n FROM t WHERE a IS NULL OR a < 0 LIMIT 17 OFFSET 5",
        ];
        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, FilteredDistinctPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
