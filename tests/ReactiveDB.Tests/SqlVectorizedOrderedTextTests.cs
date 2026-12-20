// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered ordinal text predicates against scalar SQL and their vector dispatch.</summary>
public sealed class SqlVectorizedOrderedTextTests
{
    /// <summary>Checks every ordered operator and reversed literal form with Unicode and null lanes.</summary>
    /// <param name="predicate">Ordered text predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s < 'é'")]
    [Arguments("s <= 'é'")]
    [Arguments("s > 'é'")]
    [Arguments("s >= 'é'")]
    [Arguments("'é' < s")]
    [Arguments("'é' <= s")]
    [Arguments("'é' > s")]
    [Arguments("'é' >= s")]
    [Arguments("s < ''")]
    [Arguments("s >= 'can''t'")]
    [Arguments("s <= '😀'")]
    [Arguments("s > 'é'")]
    public async Task OrderedPredicatesMatchRowEngine(string predicate)
    {
        var db = await CreateAsync();
        var aggregate = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c, SUM(a) AS s FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(aggregate.StartsWith('!')).IsFalse();
        var projection = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT a FROM t WHERE {predicate}", "scan, filter, projection");
        await Assert.That(projection.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks compound ordered predicates across scan batches and nullable numeric lanes.</summary>
    /// <param name="predicate">Compound filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s BETWEEN 'X' AND 'é'")]
    [Arguments("s < 'é' AND a > 2")]
    [Arguments("'X' <= s OR a < 0")]
    [Arguments("(s > 'e' OR s IS NULL) AND a BETWEEN 0 AND 8")]
    [Arguments("s IS NOT NULL AND s <= '😀'")]
    [Arguments("s >= 'X' AND s < 'é'")]
    public async Task CompoundPredicatesCrossBatches(string predicate)
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 4 = 0 THEN NULL WHEN i % 4 = 1 THEN 'é' WHEN i % 4 = 2 THEN 'X' ELSE '😀' END, i % 11 FROM range(5000) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c, SUM(a) AS s FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks SQL unknown semantics for all ordered operators on an all-null text column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedNullLanesNeverMatch()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL), (NULL)", CancellationToken.None);
        foreach (var operation in new[] { "<", "<=", ">", ">=" })
        {
            foreach (var predicate in new[] { $"s {operation} 'x'", $"'x' {operation} s" })
            {
                var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
                await Assert.That(result).StartsWith("c=Int64:0;");
            }
        }
    }

    /// <summary>Creates ordinal boundaries, normalization distinctions and escaped literals.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, 1), ('', 2), ('X', 3), ('x', 4), ('can''t', 5), ('e', 6), ('é', 7), ('é', 8), ('😀', 9), ('中', 10), ('é', NULL)",
            CancellationToken.None);
        return db;
    }
}
