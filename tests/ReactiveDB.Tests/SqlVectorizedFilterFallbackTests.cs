// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies unsupported aggregate FILTER shapes retain row-engine semantics and plans.</summary>
public sealed class SqlVectorizedFilterFallbackTests
{
    /// <summary>Input size crossing a vector batch boundary.</summary>
    private const int Rows = 2051;

    /// <summary>Checks unsupported arguments, bindings and predicates against the row engine.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT SUM(DISTINCT a) FILTER (WHERE k > 2) AS total FROM t")]
    [Arguments("SELECT MEDIAN(a) FILTER (WHERE k > 2) AS middle FROM t")]
    [Arguments("SELECT COUNT(*) AS all_rows, SUM(DISTINCT a) FILTER (WHERE a > 0) AS total FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE a > 0 AND ABS(k) > 2) AS count FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE a > 0 OR ABS(k) > 2) AS count FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE CASE WHEN k > 2 THEN a ELSE 0 END > 0) AS count FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE a > (SELECT 0)) AS count FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE s COLLATE nocase = 'X') AS count FROM t")]
    [Arguments("SELECT MIN(s COLLATE nocase) FILTER (WHERE a > 0) AS first_text FROM t")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE a > 0 AND s COLLATE nocase = 'X') AS count FROM t")]
    public async Task UnsupportedFiltersRetainRowEngine(string sql)
    {
        var db = await SqlVectorizedFixture.CreateAsync(Rows);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }

    /// <summary>Computes supported aggregate arguments and predicates using local filters.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="plan">Expected lowered plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT SUM(a + 1) FILTER (WHERE k > 2) AS total FROM t", "scan, aggregate filter, computed input, aggregate")]
    [Arguments("SELECT COUNT(a * 2) FILTER (WHERE k > 2) AS count FROM t", "scan, aggregate filter, computed input, aggregate")]
    [Arguments("SELECT k, SUM(a + 1) FILTER (WHERE a > 0) AS total FROM t GROUP BY k ORDER BY k", "scan, aggregate filter, computed input, grouped aggregate")]
    [Arguments("SELECT COUNT(*) FILTER (WHERE a + 1 > k) AS count FROM t", SqlVectorizedFixture.LocalAggregate)]
    [Arguments("SELECT SUM(a) FILTER (WHERE a + 1 > 2) AS total FROM t", SqlVectorizedFixture.LocalAggregate)]
    [Arguments("SELECT k, COUNT(*) FILTER (WHERE a + 1 > k) AS count FROM t GROUP BY k ORDER BY k", SqlVectorizedFixture.LocalGrouped)]
    public async Task ComputedPathsMatchRowEngine(string sql, string plan)
    {
        var db = await SqlVectorizedFixture.CreateAsync(Rows);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }

    /// <summary>Only the inner projection lowers when a derived table feeds the aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DerivedSourceRetainsItsProjection()
    {
        var db = await SqlVectorizedFixture.CreateAsync(Rows);
        const string sql = "SELECT SUM(a) FILTER (WHERE k > 2) AS total FROM (SELECT a, k FROM t) q";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, projection");
        await Assert.That(result).StartsWith("total=Decimal:");
    }
}
