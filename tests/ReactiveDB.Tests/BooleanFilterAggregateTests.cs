// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable Boolean predicates on mixed numeric aggregate batches.</summary>
public sealed class BooleanFilterAggregateTests
{
    /// <summary>Two complete batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Global aggregates with a shared nullable local filter.</summary>
    private const string GlobalQuery = "SELECT COUNT(*) FILTER (WHERE flag) AS n, SUM(a) FILTER (WHERE flag) AS total, "
        + "AVG(d) FILTER (WHERE flag) AS mean FROM t";

    /// <summary>Grouped aggregates with nullable statement and local filters.</summary>
    private const string GroupQuery = "SELECT k, COUNT(*) FILTER (WHERE flag) AS n, AVG(d) FILTER (WHERE flag) AS mean FROM t WHERE gate GROUP BY k";

    /// <summary>Matches row and vector paths for local and statement Boolean predicates.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="plan">Expected lowered operator label.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(GlobalQuery, SqlVectorizedFixture.LocalAggregate)]
    [Arguments("SELECT SUM(b) FILTER (WHERE flag) AS total, MIN(d) FILTER (WHERE flag) AS low FROM t WHERE gate", SqlVectorizedFixture.FilteredLocalAggregate)]
    [Arguments("SELECT k, SUM(a) FILTER (WHERE flag) AS total, MAX(b) FILTER (WHERE flag) AS high FROM t GROUP BY k", SqlVectorizedFixture.LocalGrouped)]
    [Arguments(GroupQuery, SqlVectorizedFixture.FilteredLocalGrouped)]
    [Arguments("SELECT k, SUM(b) FILTER (WHERE flag) AS total FROM t WHERE gate AND a >= 0 GROUP BY k", SqlVectorizedFixture.FilteredLocalGrouped)]
    public async Task NullableBooleanFiltersMatchRowEngine(string sql, string plan)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE, k INTEGER, flag BOOLEAN, gate BOOLEAN)", CancellationToken.None);
        var insert = "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 101 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i * 1000003 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE i * 1.0 / 8 END, i % 3, "
            + "CASE WHEN i % 5 = 0 THEN NULL ELSE i % 2 = 0 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE i % 3 <> 0 END FROM range("
            + RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") r(i)";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
