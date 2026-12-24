// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks promotion of nested integer arithmetic in computed batches.</summary>
public sealed class SqlIntegerBatchPromotionTests
{
    /// <summary>Expected computed plan.</summary>
    private const string Plan = "scan, computed projection";

    /// <summary>Nested integer operations preserve their exact result before promotion to DOUBLE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedIntegerOperationsMatchRowEngine()
    {
        var db = await CreateAsync();
        string[] queries =
        [
            "SELECT (b + a) + d AS v, d + (b + a) AS reverse FROM t",
            "SELECT (b - a) - d AS v, d - (b - a) AS reverse FROM t",
            "SELECT (b * a) * d AS v, d * (b * a) AS reverse FROM t",
            "SELECT (b + a) / d AS v, d / (b + a) AS reverse FROM t",
            "SELECT (b / a) + d AS v, d - (b / a) AS reverse FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }

        var rows = await db.Current.QuerySql("SELECT (b + a) + d AS v FROM t", CancellationToken.None).ToArrayAsync();
        const decimal exact = 9_007_199_254_740_995M;
        const double adjustment = 0.5D;
        await Assert.That(rows[0]["v"]).IsEqualTo(Convert.ToDouble(exact) + adjustment);
    }

    /// <summary>Promotion remains equivalent across full batches and the final partial batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedIntegerOperationsAcrossBatchBoundaries()
    {
        const int rowCount = 4099;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i % 11, i * 123, i / 2 FROM range({rowCount}) r(i)", CancellationToken.None);
        string[] queries =
        [
            "SELECT (b + a) + d AS v, d - (b - a) AS reverse FROM t",
            "SELECT (b * a) * d AS v, d + (a * b) AS reverse FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }

    /// <summary>Decimal intermediates remain exact until a floating point operator consumes them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalLiteralsPreserveExactnessAndDivisionPromotion()
    {
        var db = await CreateAsync();
        string[] queries =
        [
            "SELECT a + 1.25 AS v, 1.25 + a AS reverse FROM t",
            "SELECT b + 1.25 AS v, 1.25 - b AS reverse, b * 1.25 AS product FROM t",
            "SELECT (b + 1.25) - 2.50 AS v, (a + 1.25) * 0.50 AS product FROM t",
            "SELECT b % 2.00 AS v, 2.00 % b AS reverse, a % 0.00 AS absent FROM t",
            "SELECT a // 1.25 AS v, 1.25 // a AS reverse, a // 0.00 AS absent FROM t",
            "SELECT 1.00 // (a - 2.00) AS quotient, (a - 2.00) % 0.25 AS remainder FROM t",
            "SELECT (a + 1.25) + d AS v, d + (1.25 + a) AS reverse FROM t",
            "SELECT (a - 1.25) * d AS v, d * (1.25 - a) AS reverse FROM t",
            "SELECT (a * 1.25) / d AS v, d / (1.25 * a) AS reverse FROM t",
            "SELECT a / 1.25 AS v, 1.25 / a AS reverse FROM t",
            "SELECT (a / 1.25) + d AS v, d - (1.25 / a) AS reverse FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
    }

    /// <summary>Checks paging and filtering with exact intermediates, nulls and zero divisors.</summary>
    /// <param name="sql">Query to compare against the row evaluator.</param>
    /// <param name="plan">Expected physical plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT b * 0.125 AS v FROM t ORDER BY a LIMIT 2", "scan, top n, computed projection")]
    [Arguments("SELECT a + 0.25 AS v FROM t WHERE a > 0 LIMIT 1 OFFSET 1", "scan, filter, computed projection")]
    [Arguments("SELECT a / 0.00 AS v, a // 0.00 AS q, a % 0.00 AS r FROM t", Plan)]
    [Arguments("SELECT 1.00 // d AS x, d // 0.00 AS y, (b + 1.00) // d AS z FROM t", Plan)]
    [Arguments("SELECT b + 0.00000001 AS exact_value, (b + 0.00000001) / 3 AS ratio FROM t", Plan)]
    public async Task DecimalProjectionShapes(string sql, string plan)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Repeated products whose maximum coefficient exceeds the CLR domain stay exact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideProductUsesExactRowReader()
    {
        var db = await CreateAsync();
        const string sql = "SELECT (a * 123456789.1) * 123456789.1 AS v FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates signed values around the DOUBLE precision boundary and null operands.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (2, 9007199254740993, 0.5), (-3, -9007199254740993, 2.5), "
            + "(NULL, 7, 1.5), (4, NULL, 2.0), (5, 11, NULL)", CancellationToken.None);
        return db;
    }
}
