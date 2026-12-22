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

    /// <summary>Decimal operations retain their declared row readers, including promoted division.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalLiteralsPreserveFallbackAndDivisionPromotion()
    {
        var db = await CreateAsync();
        (string Sql, string Plan)[] queries =
        [
            ("SELECT a + 1.25 AS v, 1.25 + a AS reverse FROM t", SqlVectorizedFixture.None),
            ("SELECT (a + 1.25) + d AS v, d + (1.25 + a) AS reverse FROM t", SqlVectorizedFixture.None),
            ("SELECT (a - 1.25) * d AS v, d * (1.25 - a) AS reverse FROM t", SqlVectorizedFixture.None),
            ("SELECT (a * 1.25) / d AS v, d / (1.25 * a) AS reverse FROM t", SqlVectorizedFixture.None),
            ("SELECT a / 1.25 AS v, 1.25 / a AS reverse FROM t", SqlVectorizedFixture.None),
            ("SELECT (a / 1.25) + d AS v, d - (1.25 / a) AS reverse FROM t", SqlVectorizedFixture.None),
        ];

        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        }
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
