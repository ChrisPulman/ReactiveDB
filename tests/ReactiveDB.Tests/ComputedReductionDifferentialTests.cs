// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic reductions on reproducibly generated nullable data.</summary>
public sealed class ComputedReductionDifferentialTests
{
    /// <summary>Seed used to vary deterministic arithmetic inputs.</summary>
    private const int Seed = 1709;

    /// <summary>Two batches and an incomplete tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Global computed reduction plan label.</summary>
    private const string ComputedAggregate = "scan, computed input, aggregate";

    /// <summary>Global and direct-key reductions preserve scalar results and lower their inputs.</summary>
    /// <param name="count">Input row count.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(RecordCount)]
    public async Task SeededArithmeticReductionsMatchRowEngine(int count)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k BIGINT, a BIGINT, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i % 7, CASE WHEN i % 11 = 0 THEN NULL ELSE ((i * {Seed} + 31) % 201) - 100 END, "
            + $"(i % 9) + 1, CAST(((i * {Seed} + 17) % 99) - 49 AS DOUBLE) / 2 FROM range({count}) r(i)",
            CancellationToken.None);
        (string Sql, string Plan)[] queries =
        [
            ("SELECT COUNT(a + b) AS c, SUM(a + b) AS s, AVG(a + b) AS av, MIN(a + b) AS lo, MAX(a + b) AS hi FROM t", ComputedAggregate),
            ("SELECT COUNT(DISTINCT a % b) AS c, SUM(a // b) AS s, MIN(a * b) AS lo, MAX(b - a) AS hi FROM t", ComputedAggregate),
            ("SELECT SUM(d / b) AS s, AVG(d + a) AS av, MIN(d % b) AS lo, MAX(d // b) AS hi FROM t", ComputedAggregate),
            ("SELECT k, COUNT(DISTINCT a + b) AS c, SUM(a * b) AS s, AVG(a - b) AS av, MIN(d / b) AS lo, MAX(d + a) AS hi FROM t GROUP BY k", "scan, computed input, grouped aggregate"),
            ("SELECT k, SUM(a + b) AS s, COUNT(DISTINCT a % b) AS c FROM t WHERE a > -50 GROUP BY k", "scan, filter, computed input, grouped aggregate"),
            ("SELECT k, SUM(a + b) FILTER (WHERE b > 3) AS s, AVG(d / b) FILTER (WHERE a < 40) AS av FROM t GROUP BY k", "scan, aggregate filter, computed input, grouped aggregate"),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
