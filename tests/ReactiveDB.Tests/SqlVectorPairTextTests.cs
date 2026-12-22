// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text column comparisons in global WHERE filters across execution paths.</summary>
public sealed class SqlVectorPairTextTests
{
    /// <summary>Expected plan for a filtered count.</summary>
    private const string FilterPlan = SqlVectorizedFixture.FilteredAggregate;

    /// <summary>Checks ordinal comparisons, null-safe equality, and three-valued negation.</summary>
    /// <param name="predicate">SQL text-column predicate.</param>
    /// <param name="count">Expected selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = b", 1)]
    [Arguments("a <> b", 5)]
    [Arguments("a < b", 3)]
    [Arguments("a <= b", 4)]
    [Arguments("a > b", 2)]
    [Arguments("a >= b", 3)]
    [Arguments("NOT (a = b)", 5)]
    [Arguments("a IS DISTINCT FROM b", 7)]
    [Arguments("a IS NOT DISTINCT FROM b", 2)]
    [Arguments("a BETWEEN b AND c", 3)]
    [Arguments("a NOT BETWEEN b AND c", 3)]
    public async Task ColumnPredicates(string predicate, int count)
    {
        var db = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", FilterPlan);
        await Assert.That(actual).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Applies a prior sparse selection before comparing nullable text columns.</summary>
    /// <param name="predicate">SQL text-column predicate.</param>
    /// <param name="count">Expected selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = b", 0)]
    [Arguments("a < b", 2)]
    [Arguments("a > b", 1)]
    [Arguments("a IS DISTINCT FROM b", 5)]
    [Arguments("a IS NOT DISTINCT FROM b", 1)]
    [Arguments("a BETWEEN b AND c", 1)]
    [Arguments("a NOT BETWEEN b AND c", 2)]
    public async Task SparseSelection(string predicate, int count)
    {
        var db = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE id >= 4 AND {predicate}", FilterPlan);
        await Assert.That(actual).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Creates text pairs with case, empty strings, Unicode, and each null combination.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a VARCHAR, b VARCHAR, c VARCHAR, id INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('a','a','z',1),('A','a','z',2),('é','e','é',3),('', 'a','z',4),"
            + "(NULL,NULL,'z',5),(NULL,'a','z',6),('a',NULL,'z',7),('😀','é','😀',8),('é','é','z',9)",
            CancellationToken.None);
        return db;
    }
}
