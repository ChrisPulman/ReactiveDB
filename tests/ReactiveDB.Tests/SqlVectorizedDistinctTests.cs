// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Integral distinct counts agree across row, scalar batch and vector execution.</summary>
public sealed class SqlVectorizedDistinctTests
{
    /// <summary>Exercises empty inputs, batch boundaries, duplicates, filters and mixed reductions.</summary>
    /// <param name="rows">Number of generated records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task IntegralCountsMatchRowEngine(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        (string Sql, string Plan)[] queries =
        [
            ("SELECT COUNT(DISTINCT a) AS c, COUNT(DISTINCT b) AS b, COUNT(DISTINCT n) AS n FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT COUNT(DISTINCT a) AS c, COUNT(a) AS n, SUM(a) AS s, MIN(a) AS lo, MAX(b) AS hi FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT COUNT(DISTINCT a) AS c FROM t WHERE k > 2", SqlVectorizedFixture.FilteredAggregate),
            ("SELECT k, COUNT(DISTINCT a) AS c, COUNT(DISTINCT b) AS b, COUNT(DISTINCT n) AS n FROM t GROUP BY k", SqlVectorizedFixture.Grouped),
            ("SELECT g, COUNT(DISTINCT a) AS c, COUNT(*) AS n, SUM(a) AS s FROM t WHERE a < 20 GROUP BY g", SqlVectorizedFixture.FilteredGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Null and zero keys stay separate and repeated values remain distinct across batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableKeysAndCrossBatchDuplicates()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k BIGINT, a BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT CASE WHEN i % 2 = 0 THEN NULL ELSE 0 END, CASE WHEN i % 7 = 0 THEN NULL ELSE i % 3 END FROM range(5000) r(i)", CancellationToken.None);
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT a) AS c FROM t", SqlVectorizedFixture.Aggregate);
        await Assert.That(global).StartsWith("c=Int64:3;");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, COUNT(DISTINCT a) AS c FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT a) AS c FROM t WHERE a > 99", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(empty).StartsWith("c=Int64:0;");
        var nulls = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT a) AS c FROM t WHERE a IS NULL", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(nulls).StartsWith("c=Int64:0;");
    }

    /// <summary>Unsupported DISTINCT shapes keep row execution and preserve their results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedDistinctArgumentsFallBack()
    {
        const int sampleRows = 300;
        var db = await SqlVectorizedFixture.CreateAsync(sampleRows);
        string[] queries =
        [
            "SELECT COUNT(DISTINCT a + 1) AS c FROM t",
            "SELECT COUNT(DISTINCT d) AS c FROM t",
            "SELECT SUM(DISTINCT a) AS s FROM t",
            "SELECT AVG(DISTINCT b) AS a FROM t",
        ];
        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
