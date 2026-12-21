// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies instrumentation for computed projection scans.</summary>
public sealed class SqlComputedExplainTests
{
    /// <summary>Two complete batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Reports the selected operators, nonempty input batches and returned rows.</summary>
    /// <param name="count">Number of input records.</param>
    /// <param name="query">Computed projection and optional predicate or limit.</param>
    /// <param name="operators">Expected vectorized operators.</param>
    /// <param name="batches">Expected nonempty input batches.</param>
    /// <param name="rows">Expected output rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, "SELECT d + 1 AS value FROM t", "scan, computed projection", "0", "0")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t", "scan, computed projection", "3", "4099")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g >= 0", "scan, filter, computed projection", "3", "4099")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE a > 999999", "scan, filter, computed projection", "3", "0")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t LIMIT 2", "scan, computed projection", "1", "2")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g >= 0 LIMIT 2", "scan, filter, computed projection", "1", "2")]
    public async Task AnalyzeReportsComputedScan(int count, string query, string operators, string batches, string rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        var sql = $"EXPLAIN ANALYZE {query}";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, sql, SqlVectorizedFixture.Vectorized)).IsEqualTo(operators);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, sql, "vectorized_batches")).IsEqualTo(batches);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, sql, "actual_rows")).IsEqualTo(rows);
    }
}
