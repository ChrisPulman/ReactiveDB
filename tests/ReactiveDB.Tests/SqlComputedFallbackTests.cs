// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed query plans against row execution.</summary>
public sealed class SqlComputedFallbackTests
{
    /// <summary>Computed expressions preserve row semantics and report their expected plans.</summary>
    /// <param name="sql">Query to execute.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT CAST(d AS DOUBLE) + 1 AS value FROM t", SqlVectorizedFixture.None)]
    [Arguments("SELECT ABS(d) AS value FROM t", SqlVectorizedFixture.None)]
    [Arguments("SELECT d % 1 AS value FROM t", "scan, computed projection")]
    [Arguments("SELECT ABS(d) + 1 AS value FROM t", SqlVectorizedFixture.None)]
    [Arguments("SELECT (a + 1) + d AS value FROM t", "scan, computed projection")]
    [Arguments("SELECT a + 1 AS value FROM t", "scan, computed projection")]
    [Arguments("SELECT DISTINCT d + 1 AS value FROM t", "scan, distinct, computed projection")]
    [Arguments("SELECT d + 1 AS value FROM t ORDER BY value", "scan, sort, computed projection")]
    [Arguments("SELECT d + 1 AS value FROM t WHERE a + 1 > 2", "scan, filter, computed projection")]
    public async Task ComputationsMatchRowEngine(string sql, string operators)
    {
        const int sampleRows = 25;
        var db = await SqlVectorizedFixture.CreateAsync(sampleRows);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }
}
