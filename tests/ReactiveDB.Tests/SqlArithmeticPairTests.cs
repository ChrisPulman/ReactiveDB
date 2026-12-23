// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized comparisons between arithmetic expressions and columns.</summary>
public sealed class SqlArithmeticPairTests
{
    /// <summary>Compares execution paths and checks exact counts and the filtered aggregate plan.</summary>
    /// <param name="predicate">SQL comparison over nullable numeric columns.</param>
    /// <param name="expected">Number of selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + 1 = b - 1", 3)]
    [Arguments("a + 1 < b - 1", 0)]
    [Arguments("a + 1 >= b - 1", 4)]
    [Arguments("a < b - 1", 3)]
    [Arguments("b - 1 > a", 3)]
    [Arguments("b = a + 2", 3)]
    [Arguments("a + 2 = b", 3)]
    [Arguments("b = d + 0.5", 4)]
    [Arguments("d + 0.5 = b", 4)]
    [Arguments("a + 1 IS NOT DISTINCT FROM b - 1", 4)]
    [Arguments("a + 1 IS DISTINCT FROM b - 1", 3)]
    [Arguments("a IS NOT DISTINCT FROM b - 2", 4)]
    [Arguments("b - 2 IS DISTINCT FROM a", 3)]
    [Arguments("b IS NOT DISTINCT FROM d + 0.5", 5)]
    [Arguments("d + 0.5 IS DISTINCT FROM b", 2)]
    public async Task ArithmeticPair_PreservesComparisonsAndNulls(string predicate, int expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,3,2.5),(2,4,3.5),(5,2,3.0),(NULL,4,3.5),(2,NULL,2.0),(NULL,NULL,NULL),(3,5,4.5)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"n=Int64:{expected};\n");
    }
}
