// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable integer arithmetic projections across batch boundaries.</summary>
public sealed class SqlIntegerBatchProjectionTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Integer expressions retain row results, aliases and null propagation on all execution paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleComputedProjectionsMatchRowEngine()
    {
        var database = await CreateAsync();
        string[] queries =
        [
            "SELECT a + c AS total, a - c AS difference, a * c AS product FROM t",
            "SELECT b + d AS total, b - d AS difference, b * d AS product FROM t",
            "SELECT (a + 3) * (c - 2) AS total, 10 - (a * 2) AS difference FROM t",
            "SELECT (b - 5) + (d * 3) AS total, 100 - (b + d) AS difference FROM t",
            "SELECT a + b AS total, b - a AS difference, a * d AS product FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, computed projection");
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RecordCount);
            await Assert.That(result.Contains("total=:;", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Contains("difference=:;", StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Creates independently nullable integer columns with signed values in safe arithmetic ranges.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, c INTEGER, b BIGINT, d BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i - 2000 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i % 17 - 8 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE i * 1000003 - 2000000000 END, "
            + "CASE WHEN i % 5 = 0 THEN NULL ELSE i * 37 - 5000 END FROM range(4099) r(i)",
            CancellationToken.None);
        return database;
    }
}
