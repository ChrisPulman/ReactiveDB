// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks DOUBLE reductions with composite text and integer grouping keys.</summary>
public sealed class SqlVectorizedKeyedDoublesTests
{
    /// <summary>Checks nullable keys and values, including an all-null group and repeated keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedKeysAndNullValuesMatchRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, k INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('a', 1, 1.5), ('a', 1, 2.5), ('a', 1, NULL), ('a', NULL, -2.0), ('a', NULL, 4.0), (NULL, 1, NULL), (NULL, 1, NULL), ('', 1, 8.0), (NULL, NULL, 3.0)",
            CancellationToken.None);
        const string terms = "COUNT(d) AS c, SUM(d) AS total, AVG(d) AS mean, MIN(d) AS lo, MAX(d) AS hi";
        string[] queries =
        [
            $"SELECT s, k, {terms} FROM t GROUP BY s, k",
            $"SELECT k, s, {terms} FROM t GROUP BY k, s",
            $"SELECT s, {terms} FROM t GROUP BY s",
        ];
        foreach (var query in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }

        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT s, k, {terms} FROM t WHERE d IS NOT NULL GROUP BY s, k",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();

        const int expectedGroups = 5;
        const long expectedCount = 2;
        const decimal expectedTotal = 4M;
        const decimal expectedMean = 2M;
        const decimal expectedMin = 1.5M;
        const decimal expectedMax = 2.5M;
        var rows = await db.Current.QuerySql($"SELECT s, k, {terms} FROM t GROUP BY s, k", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedGroups);
        var foundA = false;
        var foundNull = false;
        foreach (var row in rows)
        {
            if (Equals(row["s"], "a") && row["k"] is not null && Convert.ToInt32(row["k"]) == 1)
            {
                foundA = true;
                await Assert.That(Convert.ToInt64(row["c"])).IsEqualTo(expectedCount);
                await Assert.That(Convert.ToDecimal(row["total"])).IsEqualTo(expectedTotal);
                await Assert.That(Convert.ToDecimal(row["mean"])).IsEqualTo(expectedMean);
                await Assert.That(Convert.ToDecimal(row["lo"])).IsEqualTo(expectedMin);
                await Assert.That(Convert.ToDecimal(row["hi"])).IsEqualTo(expectedMax);
            }
            else if (row["s"] is null && row["k"] is not null)
            {
                foundNull = true;
                await Assert.That(Convert.ToInt64(row["c"])).IsEqualTo(0L);
                await Assert.That(row["total"]).IsNull();
                await Assert.That(row["mean"]).IsNull();
                await Assert.That(row["lo"]).IsNull();
                await Assert.That(row["hi"]).IsNull();
            }
        }

        await Assert.That(foundA).IsTrue();
        await Assert.That(foundNull).IsTrue();
    }

    /// <summary>Checks empty and multi-batch inputs with recurring composite keys.</summary>
    /// <param name="rows">Number of generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task BatchBoundariesMatchRowEngine(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s TEXT, k BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 7 = 0 THEN NULL WHEN i % 2 = 0 THEN 'even' ELSE 'odd' END, "
            + "CASE WHEN i % 11 = 0 THEN NULL ELSE i % 5 END, "
            + $"CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 17) * 0.5 - 4 END FROM range({rows}) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT s, k, COUNT(d) AS c, SUM(d) AS total, AVG(d) AS mean, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY s, k",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Preserves early sums while a later batch grows the rented group buffer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrowsDenseGroups()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE sensors (site VARCHAR, k INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO sensors SELECT 'hub', CASE WHEN i < 2048 THEN 0 ELSE i % 128 END, i % 7 FROM range(5000) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT site, k, COUNT(*) AS n, SUM(d) AS total FROM sensors GROUP BY site, k",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result).Contains("site=String:hub;k=Int32:0;n=Int64:2072;");
    }
}
