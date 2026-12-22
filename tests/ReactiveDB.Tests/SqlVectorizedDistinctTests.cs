// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Distinct counts agree across row, scalar batch and vector execution.</summary>
public sealed class SqlVectorizedDistinctTests
{
    /// <summary>Zero distinct count.</summary>
    private const string EmptyCount = "c=Int64:0;";

    /// <summary>Computed distinct inputs lower to the batch reduction path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedDistinctArgumentLowers()
    {
        const int sampleRows = 300;
        var db = await SqlVectorizedFixture.CreateAsync(sampleRows);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT a + 1) AS c FROM t", "scan, computed input, aggregate");
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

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
        await Assert.That(empty).StartsWith(EmptyCount);
        var nulls = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT a) AS c FROM t WHERE a IS NULL", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(nulls).StartsWith(EmptyCount);
    }

    /// <summary>Double distinct counts handle selected rows, nulls, empty input and shared reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleCountsAndSharedReductions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT i, CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 4) * 0.5 END FROM range(5000) r(i)", CancellationToken.None);
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT d) AS c, COUNT(d) AS n, SUM(d) AS s, MIN(d) AS lo, MAX(d) AS hi, COUNT(DISTINCT d) AS again FROM t",
            SqlVectorizedFixture.Aggregate);
        await Assert.That(global).StartsWith("c=Int64:4;n=Int64:4285;");
        await Assert.That(global).Contains("again=Int64:4;");
        var selected = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT d) AS c, COUNT(d) AS n, SUM(d) AS s FROM t WHERE id < 100",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(selected).StartsWith("c=Int64:4;n=Int64:85;");
        var nulls = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT d) AS c FROM t WHERE d IS NULL", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(nulls).StartsWith(EmptyCount);
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT COUNT(DISTINCT d) AS c FROM t WHERE id < 0", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(empty).StartsWith(EmptyCount);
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
