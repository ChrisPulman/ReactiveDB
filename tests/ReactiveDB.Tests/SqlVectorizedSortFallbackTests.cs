// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed secondary sort keys and unsupported sort fallbacks.</summary>
public sealed class SqlVectorizedSortFallbackTests
{
    /// <summary>Compares complete and bounded sorts with the row engine.</summary>
    /// <param name="sql">Query with an unsupported secondary key or source.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id, a, s FROM t ORDER BY a, s COLLATE nocase", SqlVectorizedFixture.None)]
    [Arguments("SELECT id, a, s FROM t ORDER BY a, s COLLATE nocase LIMIT 2 OFFSET 1", SqlVectorizedFixture.None)]
    [Arguments("SELECT id, a, cost FROM t ORDER BY a, cost DESC", SqlVectorizedFixture.None)]
    [Arguments("SELECT id, a, cost FROM t ORDER BY a, cost DESC LIMIT 2 OFFSET 1", SqlVectorizedFixture.None)]
    [Arguments("SELECT id, a, a % 2 AS computed FROM t ORDER BY a, computed DESC", "scan, sort, computed projection")]
    [Arguments("SELECT id, a, a % 2 AS computed FROM t ORDER BY a, computed DESC LIMIT 2 OFFSET 1", "scan, top n, computed projection")]
    [Arguments("SELECT i FROM range(4) r(i) ORDER BY i DESC", SqlVectorizedFixture.None)]
    [Arguments("SELECT i FROM range(4) r(i) ORDER BY i DESC LIMIT 2 OFFSET 1", SqlVectorizedFixture.None)]
    public async Task SortsMatchExpectedPlan(string sql, string operators)
    {
        const string schema = "CREATE TABLE t (id INTEGER, a INTEGER, s VARCHAR, cost DECIMAL(8,2))";
        const string rows = "INSERT INTO t VALUES (1, 1, 'b', 2.50), (2, 1, 'A', 1.25), (3, 1, 'a', NULL), (4, 2, NULL, 3.75)";
        var db = new Database();
        _ = await db.ExecuteSqlAsync(schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(rows, CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }
}
