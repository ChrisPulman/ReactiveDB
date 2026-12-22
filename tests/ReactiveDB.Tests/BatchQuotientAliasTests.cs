// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient and remainder aliases used by batch top n ordering.</summary>
public sealed class BatchQuotientAliasTests
{
    /// <summary>Expected lowering for computed top n projections.</summary>
    private const string TopPlan = "scan, top n, computed projection";

    /// <summary>Checks arithmetic aliases as primary and secondary keys, including zero and null divisors.</summary>
    /// <param name="ordering">Ordering of projected aliases.</param>
    /// <param name="expected">Expected typed rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("q ASC NULLS FIRST, r DESC NULLS LAST, id", "id=Int32:4;q=:;r=:;\nid=Int32:5;q=:;r=:;\nid=Int32:3;q=Int32:2;r=Int32:1;\n")]
    [Arguments("r DESC NULLS LAST, q ASC NULLS FIRST, id", "id=Int32:1;q=Int32:3;r=Int32:2;\nid=Int32:3;q=Int32:2;r=Int32:1;\nid=Int32:2;q=Int32:3;r=Int32:0;\n")]
    public async Task ArithmeticAliasesOrderAcrossExecutionPaths(string ordering, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, divisor INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 11, 3), (2, 9, 3), (3, 7, 3), (4, 8, 0), (5, 8, NULL)", CancellationToken.None);
        var sql = $"SELECT id, a // divisor AS q, a % divisor AS r FROM t ORDER BY {ordering} LIMIT 3";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, TopPlan);
        await Assert.That(result).IsEqualTo(expected);
    }
}
