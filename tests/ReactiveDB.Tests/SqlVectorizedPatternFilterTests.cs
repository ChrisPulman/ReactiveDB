// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares aggregate-local LIKE filters across SQL execution paths.</summary>
public sealed class SqlVectorizedPatternFilterTests
{
    /// <summary>Independent pattern masks and an unfiltered reduction share the same input.</summary>
    private const string Reductions = "COUNT(*) AS n, COUNT(*) FILTER (WHERE s LIKE 'a%') AS prefix_count, "
        + "COUNT(s) FILTER (WHERE s LIKE '_z') AS suffix_count, SUM(v) FILTER (WHERE s LIKE 'a%') AS total, "
        + "MIN(s) FILTER (WHERE s LIKE 'a%') AS lo, MAX(s) FILTER (WHERE s LIKE 'missing%') AS absent";

    /// <summary>Global aggregates honor separate LIKE masks and an outer predicate.</summary>
    /// <param name="outerFilter">Whether to remove the first two input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GlobalPatterns(bool outerFilter)
    {
        var database = await CreateAsync();
        var where = outerFilter ? " WHERE id > 2" : string.Empty;
        var sql = $"SELECT {Reductions} FROM t{where}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            sql,
            outerFilter ? SqlVectorizedFixture.FilteredLocalAggregate : SqlVectorizedFixture.LocalAggregate);
        var counts = outerFilter ? "n=Int64:6;prefix_count=Int64:2;suffix_count=Int64:2;" : "n=Int64:8;prefix_count=Int64:4;suffix_count=Int64:2;";
        await Assert.That(result.StartsWith(counts, StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("absent=:;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Groups with no pattern matches remain present, including a null key.</summary>
    /// <param name="outerFilter">Whether to remove the first two input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GroupedPatterns(bool outerFilter)
    {
        var database = await CreateAsync();
        const int groups = 3;
        var where = outerFilter ? " WHERE id > 2" : string.Empty;
        var sql = $"SELECT g, {Reductions} FROM t{where} GROUP BY g";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            sql,
            outerFilter ? SqlVectorizedFixture.FilteredLocalGrouped : SqlVectorizedFixture.LocalGrouped);
        var rows = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(result.Contains("g=String:b;n=Int64:3;prefix_count=Int64:0;suffix_count=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("g=:;n=Int64:2;prefix_count=Int64:1;suffix_count=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("absent=:;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Pattern masks reset across batches and empty filtered inputs.</summary>
    /// <param name="rows">Number of generated input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(5000)]
    public async Task PatternMasksAcrossBatches(int rows)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN 'apple' WHEN i % 3 = 1 THEN 'bz' ELSE NULL END, i FROM range({rows}) r(i)",
            CancellationToken.None);
        const string sql = "SELECT COUNT(*) AS n, COUNT(*) FILTER (WHERE s LIKE 'a%') AS matched, "
            + "COUNT(s) FILTER (WHERE s LIKE '_z') AS short_match FROM t WHERE id >= 4096";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredLocalAggregate);
        var expected = rows == 0 ? "n=Int64:0;matched=Int64:0;short_match=Int64:0;\n" : "n=Int64:904;matched=Int64:301;short_match=Int64:302;\n";
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Creates case-distinct, nullable and unmatched text across three groups.</summary>
    /// <returns>The input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g VARCHAR, s VARCHAR, v INTEGER, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('a','apple',1,1),('a','apricot',2,2),('a','avocado',3,3),"
            + "('b','bz',4,4),('b','Apple',5,5),('b',NULL,6,6),(NULL,'az',7,7),(NULL,'z',8,8)",
            CancellationToken.None);
        return database;
    }
}
