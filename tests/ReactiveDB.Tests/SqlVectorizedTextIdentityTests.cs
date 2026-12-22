// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered null-safe identity predicates over ordinal text.</summary>
public sealed class SqlVectorizedTextIdentityTests
{
    /// <summary>Text identity distinguishes nulls, case, empty values, Unicode and escaped quotes.</summary>
    /// <param name="literal">SQL literal on the right side of the predicate.</param>
    /// <param name="matching">Number of rows identical to the literal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("''", 1)]
    [Arguments("'é'", 1)]
    [Arguments("'你好'", 1)]
    [Arguments("'can''t'", 1)]
    [Arguments("'x'", 2)]
    [Arguments("'X'", 1)]
    [Arguments("'missing'", 0)]
    [Arguments("NULL", 2)]
    public async Task TextIdentity_MatchesRowEngine(string literal, int matching)
    {
        var db = await CreateAsync();
        const int total = 10;
        var equal = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c FROM t WHERE s IS NOT DISTINCT FROM {literal}",
            SqlVectorizedFixture.FilteredAggregate);
        var distinct = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c FROM t WHERE s IS DISTINCT FROM {literal}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(equal).IsEqualTo($"c=Int64:{matching};\n");
        await Assert.That(distinct).IsEqualTo($"c=Int64:{total - matching};\n");
    }

    /// <summary>Identity predicates compose with LIKE in conjunctions and disjunctions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TextIdentity_WithLike_MatchesRowEngine()
    {
        var db = await CreateAsync();
        var conjunction = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(*) AS c FROM t WHERE s IS DISTINCT FROM 'x' AND s LIKE 'can%'",
            SqlVectorizedFixture.FilteredAggregate);
        var disjunction = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(*) AS c FROM t WHERE s IS NOT DISTINCT FROM NULL OR s LIKE 'can%'",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(conjunction).IsEqualTo("c=Int64:1;\n");
        await Assert.That(disjunction).IsEqualTo("c=Int64:3;\n");
    }

    /// <summary>Identity masks retain their null and text semantics across batch boundaries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TextIdentity_AcrossBatches_MatchesRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN '' WHEN i % 5 = 2 THEN 'é' "
            + "WHEN i % 5 = 3 THEN 'can''t' ELSE 'x' END FROM range(5000) r(i)", CancellationToken.None);
        var equal = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(*) AS c FROM t WHERE s IS NOT DISTINCT FROM 'é'",
            SqlVectorizedFixture.FilteredAggregate);
        var distinct = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(*) AS c FROM t WHERE s IS DISTINCT FROM NULL",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(equal).IsEqualTo("c=Int64:1000;\n");
        await Assert.That(distinct).IsEqualTo("c=Int64:4000;\n");
    }

    /// <summary>Creates a table containing nullable and ordinally distinct text values.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL), (NULL), (''), ('é'), ('e'), ('你好'), ('can''t'), ('x'), ('x'), ('X')",
            CancellationToken.None);
        return db;
    }
}
