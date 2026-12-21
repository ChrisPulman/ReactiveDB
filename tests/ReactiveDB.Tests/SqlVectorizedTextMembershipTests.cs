// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal text membership selection against row execution.</summary>
public sealed class SqlVectorizedTextMembershipTests
{
    /// <summary>Checks membership, SQL null behavior, duplicates and literal decoding.</summary>
    /// <param name="predicate">Selection predicate.</param>
    /// <param name="count">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s IN ('x','x','a,b','can''t','é','😀')", 6L)]
    [Arguments("s IN ('x',NULL)", 2L)]
    [Arguments("s NOT IN ('x',NULL)", 0L)]
    [Arguments("s IN (NULL,NULL)", 0L)]
    [Arguments("s NOT IN ('x','a,b')", 7L)]
    [Arguments("s NOT IN ('')", 9L)]
    [Arguments("s IN ('é')", 1L)]
    [Arguments("s IN ('x','X') AND id NOT BETWEEN 2 AND 2", 2L)]
    [Arguments("(s IN ('x') OR s IS NULL) AND id NOT BETWEEN 3 AND 3", 2L)]
    public async Task OrdinalMembership(string predicate, long count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }

    /// <summary>Collated membership retains row semantics and does not select the ordinal kernel.</summary>
    /// <param name="predicate">Collated selection predicate.</param>
    /// <param name="count">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s COLLATE nocase IN ('x','X')", 3L)]
    [Arguments("s COLLATE nocase IN ('x',NULL)", 3L)]
    [Arguments("s COLLATE nocase NOT IN ('x')", 7L)]
    [Arguments("s COLLATE nocase NOT IN ('x',NULL)", 0L)]
    public async Task CollationUsesRowEngine(string predicate, long count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }

    /// <summary>Preserves membership and unknown results across multiple vector batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleBatches()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN 'x' WHEN i % 5 = 2 THEN 'a,b' "
            + "WHEN i % 5 = 3 THEN 'can''t' ELSE 'é' END, i FROM range(5000) r(i)",
            CancellationToken.None);
        var selected = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(*) AS c FROM t WHERE s IN ('a,b','can''t')",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(selected).IsEqualTo("c=Int64:2000;\n");
        var unknown = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(*) AS c FROM t WHERE s NOT IN ('x',NULL)",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(unknown).IsEqualTo("c=Int64:0;\n");
    }

    /// <summary>Creates duplicates, nulls, escaped literals and distinct Unicode spellings.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL,1),('x',2),('x',3),('X',4),('',5),('a,b',6),('can''t',7),('é',8),('é',9),('e',10),('😀',11)",
            CancellationToken.None);
        return database;
    }
}
