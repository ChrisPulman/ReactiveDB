// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unordered computed numeric projections against the row engine.</summary>
public sealed class SqlComputedArithmeticTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Arithmetic with literals and columns preserves values, nulls, types and operand order.</summary>
    /// <param name="count">Number of generated input records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(RecordCount)]
    public async Task ArithmeticMatchesRowEngine(int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(count);
        string[] queries =
        [
            "SELECT d + 2 AS v FROM t",
            "SELECT 2 + d AS v FROM t",
            "SELECT d - 2.5 AS v FROM t",
            "SELECT 2.5 - d AS v FROM t",
            "SELECT d * 2147483648 AS v FROM t",
            "SELECT 2147483648 * d AS v FROM t",
            "SELECT d / 2 AS v FROM t",
            "SELECT 2 / d AS v FROM t",
            "SELECT d + a AS v FROM t",
            "SELECT b - d AS v FROM t",
            "SELECT d * b AS v FROM t",
            "SELECT a / b AS v FROM t",
            "SELECT (d + a) * (b / 2) AS v FROM t",
            "SELECT (2.5 - d) / (a + d) AS v FROM t",
            "SELECT a, d + 1 AS x, d, d + 1 AS y FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Filtering and paging operate on source rows before computed outputs are produced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilterAndPageMatchRowEngine()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        string[] queries =
        [
            "SELECT d - a AS v FROM t WHERE a > 0",
            "SELECT 2 / d AS v, b FROM t WHERE d IS NOT NULL LIMIT 19 OFFSET 2040",
            "SELECT d + b AS v FROM t LIMIT 9 OFFSET 2047",
            "SELECT d * 2 AS v FROM t LIMIT 0",
        ];

        foreach (var sql in queries)
        {
            var operators = sql.Contains("WHERE", StringComparison.Ordinal) ? "scan, filter, computed projection" : "scan, computed projection";
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
