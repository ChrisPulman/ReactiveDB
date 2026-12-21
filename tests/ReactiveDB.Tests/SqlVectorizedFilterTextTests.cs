// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks local text aggregate filters against row execution.</summary>
public sealed class SqlVectorizedFilterTextTests
{
    /// <summary>Number of distinct groups in the fixture.</summary>
    private const int GroupCount = 3;

    /// <summary>Checks independent filtered counts and extrema, nulls, case and an escaped quote.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalTextFilters()
    {
        var database = await CreateAsync();
        const string query = "SELECT COUNT(*) FILTER (WHERE s = 'x') AS lower_count, COUNT(s) FILTER (WHERE s = 'X') AS upper_count, "
            + "COUNT(*) FILTER (WHERE s IS NULL) AS null_count, MIN(s) FILTER (WHERE s >= 'X') AS lo, "
            + "MAX(s) FILTER (WHERE s >= 'X') AS hi, MIN(s) FILTER (WHERE s = 'can''t') AS quoted, "
            + "MAX(s) FILTER (WHERE s = 'missing') AS absent FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, query, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result).IsEqualTo(
            "lower_count=Int64:3;upper_count=Int64:1;null_count=Int64:2;lo=String:X;hi=String:é;quoted=String:can't;absent=:;\n");
    }

    /// <summary>An outer WHERE filters input before each independent aggregate filter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalWithOuterFilter()
    {
        var database = await CreateAsync();
        const string query = "SELECT COUNT(s) FILTER (WHERE s = 'x') AS c, MIN(s) FILTER (WHERE s >= 'X') AS lo, "
            + "MAX(s) FILTER (WHERE s >= 'X') AS hi FROM t WHERE id >= 4";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, query, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).IsEqualTo("c=Int64:1;lo=String:can't;hi=String:é;\n");
    }

    /// <summary>Text group keys keep independent filter states, including null keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextGroups()
    {
        var database = await CreateAsync();
        const string terms = "g, COUNT(s) FILTER (WHERE s = 'x') AS c, MIN(s) FILTER (WHERE s >= 'X') AS lo, "
            + "MAX(s) FILTER (WHERE s >= 'X') AS hi";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {terms} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(GroupCount);
        await Assert.That(result.Contains("g=String:a;c=Int64:2;lo=String:X;hi=String:x;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("g=String:b;c=Int64:0;lo=String:e;hi=String:é;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("g=:;c=Int64:1;lo=String:x;hi=String:x;", StringComparison.Ordinal)).IsTrue();

        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT {terms} FROM t WHERE id >= 4 GROUP BY g",
            SqlVectorizedFixture.FilteredLocalGrouped);
        await Assert.That(filtered.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(GroupCount);
        await Assert.That(filtered.Contains("g=String:a;c=Int64:0;lo=String:can't;hi=String:can't;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(filtered.Contains("g=String:b;c=Int64:0;lo=String:e;hi=String:é;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(filtered.Contains("g=:;c=Int64:1;lo=String:x;hi=String:x;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Text filter masks remain correct across batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcrossBatches()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN 'x' WHEN i % 3 = 1 THEN 'X' ELSE NULL END, i FROM range(5000) r(i)",
            CancellationToken.None);
        const string sql = "SELECT COUNT(s) FILTER (WHERE s = 'x') AS c, MIN(s) FILTER (WHERE s = 'X') AS lo, "
            + "MAX(s) FILTER (WHERE s IS NULL) AS hi FROM t WHERE id >= 4096";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).IsEqualTo("c=Int64:301;lo=String:X;hi=:;\n");
    }

    /// <summary>Creates nullable, case-distinct and escaped text in three groups.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g VARCHAR, s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('a','x',1),('a','X',2),('a','x',3),('a','can''t',4),('a',NULL,5),"
            + "('b','é',6),('b','e',7),('b','',8),('b',NULL,9),(NULL,'x',10)",
            CancellationToken.None);
        return database;
    }
}
