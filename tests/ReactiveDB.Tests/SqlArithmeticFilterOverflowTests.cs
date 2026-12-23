// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic aggregate predicates evaluate only selected and reachable rows.</summary>
public sealed class SqlArithmeticFilterOverflowTests
{
    /// <summary>Expected rendered overflow.</summary>
    private const string Overflow = "!OverflowException";

    /// <summary>Arithmetic local predicates skip outer rows that would overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OuterSelectionExcludesOverflowingPredicateInputs()
    {
        var db = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE a + 1 > 0) AS n, SUM(a) FILTER (WHERE a + 1 > 0) AS total FROM t WHERE id = 0";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).IsEqualTo("n=Int64:1;total=Decimal:1;\n");
    }

    /// <summary>Boolean short circuiting avoids evaluating arithmetic on excluded local rows.</summary>
    /// <param name="predicate">Predicate excluding the overflowing row before arithmetic.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = 0 AND a + 1 > 0", "n=Int64:1;\n")]
    [Arguments("id = 1 OR a + 1 > 0", "n=Int64:2;\n")]
    [Arguments("id < 0 AND a + 1 > 0", "n=Int64:0;\n")]
    public async Task LocalBooleanShortCircuitPreservesErrors(string predicate, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT COUNT(*) FILTER (WHERE {predicate}) AS n FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>An empty outer selection never evaluates overflowing local arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyOuterSelectionDoesNotEvaluatePredicate()
    {
        var db = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE a + 1 > 0) AS n, SUM(a) FILTER (WHERE a + 1 > 0) AS total FROM t WHERE id < 0";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).IsEqualTo("n=Int64:0;total=:;\n");
    }

    /// <summary>Arithmetic errors remain observable when their local predicate input is selected.</summary>
    /// <param name="outer">Optional outer selection retaining the bad row.</param>
    /// <param name="plan">Expected lowered plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", SqlVectorizedFixture.LocalAggregate)]
    [Arguments(" WHERE id = 1", SqlVectorizedFixture.FilteredLocalAggregate)]
    public async Task ActiveOverflowIsNotSuppressed(string outer, string plan)
    {
        var db = await CreateAsync();
        var sql = $"SELECT COUNT(*) FILTER (WHERE a + 1 > 0) AS n FROM t{outer}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result).IsEqualTo(Overflow);
    }

    /// <summary>Creates a safe row followed by an overflowing integer predicate operand.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (0,1),(1,2147483647)", CancellationToken.None);
        return db;
    }
}
