// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null-safe identity predicates between numeric columns.</summary>
public sealed class SqlVectorPairIdentityTests
{
    /// <summary>Compares the row engine and both vectorized paths for numeric identity predicates.</summary>
    /// <param name="predicate">Predicate applied to each pair of columns.</param>
    /// <param name="matching">Expected number of matching rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a IS DISTINCT FROM b", 4)]
    [Arguments("b IS DISTINCT FROM a", 4)]
    [Arguments("a IS NOT DISTINCT FROM b", 2)]
    [Arguments("b IS NOT DISTINCT FROM a", 2)]
    [Arguments("a IS DISTINCT FROM d", 3)]
    [Arguments("d IS DISTINCT FROM a", 3)]
    [Arguments("a IS NOT DISTINCT FROM d", 3)]
    [Arguments("d IS NOT DISTINCT FROM a", 3)]
    [Arguments("a IS NULL AND b IS NULL AND a IS NOT DISTINCT FROM b", 1)]
    [Arguments("a IS NULL AND b IS NULL AND a IS DISTINCT FROM b", 0)]
    [Arguments("NOT (NOT (a IS DISTINCT FROM b))", 4)]
    [Arguments("NOT (a IS DISTINCT FROM b AND d IS NOT DISTINCT FROM a)", 5)]
    [Arguments("a IS DISTINCT FROM b AND d IS DISTINCT FROM a", 3)]
    [Arguments("a IS NOT DISTINCT FROM b OR d IS NOT DISTINCT FROM a", 3)]
    public async Task PairIdentity_MatchesRowEngine(string predicate, int matching)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{matching};\n");
    }

    /// <summary>Creates numeric pairs with equal, unequal and null values.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL, NULL), (NULL, 1, 1.0), (1, NULL, NULL), "
            + "(1, 1, 1.0), (1, 2, 1.5), (2, 1, 2.0)",
            CancellationToken.None);
        return database;
    }
}
