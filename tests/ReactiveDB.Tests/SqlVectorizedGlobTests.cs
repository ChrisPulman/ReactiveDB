// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal GLOB filters against row execution.</summary>
public sealed class SqlVectorizedGlobTests
{
    /// <summary>Checks wildcard, class, escape, case, Unicode and null semantics on lowered filters.</summary>
    /// <param name="predicate">SQL predicate to evaluate.</param>
    /// <param name="count">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s GLOB 'a*'", 4)]
    [Arguments("s NOT GLOB 'a*'", 7)]
    [Arguments("s ~~~ '???'", 4)]
    [Arguments("s GLOB '[a-c]*'", 5)]
    [Arguments("s GLOB '[!a-c]*'", 5)]
    [Arguments("s GLOB '[]]'", 1)]
    [Arguments("s GLOB '?'", 5)]
    [Arguments("s GLOB '*'", 11)]
    [Arguments("s GLOB ''", 1)]
    [Arguments(@"s GLOB 'a\*b'", 1)]
    [Arguments("s GLOB '[😀-🙏]'", 1)]
    [Arguments("s IS NULL OR s GLOB 'a*'", 5)]
    public async Task FilterMatchesRowExecution(string predicate, int count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }

    /// <summary>Checks positive and negative GLOB masks in aggregate-local filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregateFilters()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE s GLOB 'a*') AS matched, "
            + "COUNT(*) FILTER (WHERE s NOT GLOB 'a*') AS unmatched, "
            + "COUNT(*) FILTER (WHERE s IS NULL) AS nulls FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result).IsEqualTo("matched=Int64:4;unmatched=Int64:7;nulls=Int64:1;\n");
    }

    /// <summary>Checks filtering across vector batches with null and case-distinct values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcrossBatches()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN 'abc' WHEN i % 3 = 1 THEN 'ABC' ELSE NULL END, i FROM range(5000) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(*) AS c FROM t WHERE id >= 4096 AND s GLOB 'a*'",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo("c=Int64:301;\n");
    }

    /// <summary>Creates text values covering the tested pattern constructs.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('abc'),('ABC'),('ab'),('a*b'),('a?b'),('b'),('x'),(']'),('é'),('😀'),(''),(NULL)",
            CancellationToken.None);
        return database;
    }
}
