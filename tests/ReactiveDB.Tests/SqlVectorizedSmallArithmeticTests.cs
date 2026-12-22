// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed arithmetic over narrow integer and DOUBLE columns.</summary>
public sealed class SqlVectorizedSmallArithmeticTests
{
    /// <summary>Two complete batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Mixed arithmetic preserves operand order, nulls and unsigned values across execution modes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedProjectionsMatchRowEngine()
    {
        var database = await CreateAsync();
        string[] queries =
        [
            "SELECT d + u AS value, u + d AS reverse FROM t",
            "SELECT u - d AS value, d - u AS reverse FROM t",
            "SELECT d * s AS value, s * d AS reverse FROM t",
            "SELECT s - d AS value, d - s AS reverse FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, computed projection");
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RecordCount);
            await Assert.That(result.Contains("value=:;", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Contains("value=Double:", StringComparison.Ordinal)).IsTrue();
        }

        var unsignedResult = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT d + u AS value FROM t", "scan, computed projection");
        await Assert.That(unsignedResult.Contains("value=Double:4294967295.5;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Computed mixed-type sort keys preserve null ordering and row associations.</summary>
    /// <param name="clause">Ordering and optional page.</param>
    /// <param name="plan">Expected EXPLAIN operators.</param>
    /// <param name="count">Expected output rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY score ASC NULLS LAST, id ASC", "scan, sort, computed projection", RecordCount)]
    [Arguments("ORDER BY score DESC NULLS FIRST, id ASC", "scan, sort, computed projection", RecordCount)]
    [Arguments("ORDER BY score DESC NULLS LAST, id ASC LIMIT 19 OFFSET 7", "scan, top n, computed projection", 19)]
    [Arguments("WHERE id >= 1024 ORDER BY score ASC NULLS FIRST, id ASC LIMIT 19 OFFSET 7", "scan, filter, top n, computed projection", 19)]
    public async Task ComputedOrderingMatchesRowEngine(string clause, string plan, int count)
    {
        var database = await CreateAsync();
        var sql = $"SELECT id, d + u - s AS score FROM t {clause}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(count);
    }

    /// <summary>Creates nullable inputs with negative small integers and unsigned values above Int32.MaxValue.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, u UINTEGER, s SMALLINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL WHEN i % 97 = 1 THEN 4294967295 ELSE i END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i % 61 - 30 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 11) * 0.5 END FROM range(4099) r(i)",
            CancellationToken.None);
        return database;
    }
}
