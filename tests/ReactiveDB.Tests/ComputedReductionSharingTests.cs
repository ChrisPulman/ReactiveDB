// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate arithmetic instruction sharing and bounded fallback.</summary>
public sealed class ComputedReductionSharingTests
{
    /// <summary>The computed aggregate physical plan.</summary>
    private const string Computed = "scan, computed input, aggregate";

    /// <summary>Additions that fill the instruction budget with a column and one shared literal.</summary>
    private const int AtBudget = 62;

    /// <summary>Additions that exceed the instruction budget.</summary>
    private const int OverBudget = 63;

    /// <summary>Repeated aggregate destinations share the same bounded arithmetic instructions.</summary>
    /// <param name="additions">Number of arithmetic operations.</param>
    /// <param name="plan">Expected lowering label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AtBudget, Computed)]
    [Arguments(OverBudget, SqlVectorizedFixture.None)]
    public async Task RepeatedDestinationsAtInstructionBound(int additions, string plan)
    {
        var db = await CreateAsync();
        var expression = $"a{string.Concat(Enumerable.Repeat(" + 1", additions))}";
        var sql = $"SELECT SUM({expression}) AS total, AVG({expression}) AS average, MIN({expression}) AS minimum, "
            + $"MAX({expression}) AS maximum, COUNT({expression}) AS count FROM t";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(actual.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["minimum"]).IsEqualTo(additions);
        await Assert.That(row["maximum"]).IsEqualTo(additions);
        await Assert.That(row["count"]).IsEqualTo(1L);
    }

    /// <summary>Integer literals beyond exact DOUBLE precision remain distinct during instruction interning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctLargeIntegerLiterals()
    {
        const long first = 9_007_199_254_740_992;
        const long second = 9_007_199_254_740_993;
        const string sql = "SELECT MIN(a + 9007199254740992) AS first, MIN(a + 9007199254740993) AS second FROM t";
        var db = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Computed);
        await Assert.That(actual.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first"]).IsEqualTo(first);
        await Assert.That(row["second"]).IsEqualTo(second);
    }

    /// <summary>Unsupported scalar operands retain row execution without changing the reduction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedOperandFallsBack()
    {
        var db = await CreateAsync();
        const string sql = "SELECT SUM(abs(a) + 1) AS total FROM t";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(actual.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(1M);
    }

    /// <summary>Widening shared integer expressions must leave their exact lanes intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedConsumersKeepSharedIntegerResults()
    {
        const decimal half = 0.5M;
        const string sql = "SELECT AVG((a + 1) / (a + 1)) AS ratio, MAX(a + 1) AS exact_value, "
            + "MIN((a + 1) * (a + 1)) AS squared, SUM((a + 1) / 2) AS half FROM t";
        var db = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Computed);
        await Assert.That(actual.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["exact_value"]).IsEqualTo(1);
        await Assert.That(row["squared"]).IsEqualTo(1);
        await Assert.That(row["ratio"]).IsEqualTo(1M);
        await Assert.That(row["half"]).IsEqualTo(half);
    }

    /// <summary>Creates a physical integer source with one non-null row.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync("CREATE TABLE t (a INTEGER); INSERT INTO t VALUES (0)", CancellationToken.None);
        return db;
    }
}
