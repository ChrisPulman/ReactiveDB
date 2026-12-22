// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed reduction inputs over narrow and mixed-width integer arithmetic.</summary>
public sealed class ComputedReductionWidthsTests
{
    /// <summary>Expected lowering for global computed reductions.</summary>
    private const string AggregatePlan = "scan, computed input, aggregate";

    /// <summary>Expected lowering for filtered aggregate inputs.</summary>
    private const string LocalFilterPlan = "scan, aggregate filter, computed input, aggregate";

    /// <summary>Expected lowering for computed grouping keys.</summary>
    private const string GroupPlan = "scan, computed input, grouped aggregate";

    /// <summary>Successful aggregate count for the sample inputs.</summary>
    private const string TwoValues = "n=Int64:2;";

    /// <summary>Reduces narrow signed and unsigned quotients and remainders with zero divisors and nulls.</summary>
    /// <param name="expression">Computed integer expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("tiny // divisor")]
    [Arguments("tiny % divisor")]
    [Arguments("small // divisor")]
    [Arguments("small % divisor")]
    [Arguments("utiny // divisor")]
    [Arguments("utiny % divisor")]
    [Arguments("usmall // divisor")]
    [Arguments("usmall % divisor")]
    [Arguments("wide // divisor")]
    [Arguments("wide % divisor")]
    [Arguments("tiny + wide")]
    [Arguments("wide - small")]
    [Arguments("wide * utiny")]
    public async Task WidthMatrix(string expression)
    {
        var database = await CreateAsync();
        var sql = $"SELECT COUNT({expression}) AS n, COUNT(DISTINCT {expression}) AS distinct_n, SUM({expression}) AS total, "
            + $"AVG({expression}) AS average, MIN({expression}) AS low, MAX({expression}) AS high FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, AggregatePlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        if (expression.Contains("//", StringComparison.Ordinal) || expression.Contains('%'))
        {
            await Assert.That(result.Contains(TwoValues, StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Applies aggregate-local filters before materializing quotient lanes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredQuotient()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(small // divisor) FILTER (WHERE id <> 1) AS n, SUM(small % divisor) FILTER (WHERE id <> 1) AS total FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, LocalFilterPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Contains(TwoValues, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Groups by quotient and remainder while retaining the null group for zero divisors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedRemainder()
    {
        var database = await CreateAsync();
        const string sql = "SELECT small % divisor AS remainder, COUNT(*) AS n FROM t GROUP BY small % divisor";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, GroupPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Contains("remainder=:;n=Int64:2;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates nullable integer columns spanning signed and unsigned widths.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, tiny TINYINT, small SMALLINT, utiny UTINYINT, usmall USMALLINT, wide BIGINT, divisor INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, -7, -7, 7, 7, 100, 2), (1, 7, 7, 8, 8, 200, 0), "
            + "(2, NULL, NULL, NULL, NULL, NULL, 2), (3, -8, -8, 0, 0, 50, 2)",
            CancellationToken.None);
        return database;
    }
}
