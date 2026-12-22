// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed integer quotient and remainder projections across execution modes.</summary>
public sealed class BatchQuotientMixedTests
{
    /// <summary>A full batch followed by a partial batch.</summary>
    private const int RecordCount = 2051;

    /// <summary>Expected plan for the computed projections.</summary>
    private const string ProjectionPlan = "scan, computed projection";

    /// <summary>Mixed widths and signedness retain row-engine values and promoted types in nested expressions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MixedIntegerQuotientsAndRemaindersMatchRowEngine()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s SMALLINT, i INTEGER, b BIGINT, u UINTEGER, n USMALLINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN x % 11 = 0 THEN NULL ELSE x % 61 - 30 END, "
            + "CASE WHEN x % 13 = 0 THEN NULL ELSE x % 101 - 50 END, "
            + "CASE WHEN x % 17 = 0 THEN NULL ELSE x * 100003 - 500000 END, "
            + "CASE WHEN x % 19 = 0 THEN NULL WHEN x % 97 = 1 THEN 4294967295 ELSE x END, "
            + "CASE WHEN x % 23 = 0 THEN NULL ELSE x % 31 + 1 END FROM range(2051) r(x)", CancellationToken.None);
        string[] queries =
        [
            "SELECT s // i AS value, s % i AS remainder FROM t",
            "SELECT b // s AS value, b % s AS remainder FROM t",
            "SELECT u // s AS value, u % s AS remainder FROM t",
            "SELECT s // u AS value, s % u AS remainder FROM t",
            "SELECT i // n AS value, i % n AS remainder FROM t",
            "SELECT n // b AS value, n % b AS remainder FROM t",
            "SELECT (u // n) + s AS value, (i % n) * s AS remainder FROM t",
            "SELECT (b % n) / 2 AS value, (i + s) // n AS quotient FROM t",
            "SELECT (u // n) * (s % n) AS value, (b / 2) + (i % n) AS combined FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, ProjectionPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RecordCount);
        }
    }
}
