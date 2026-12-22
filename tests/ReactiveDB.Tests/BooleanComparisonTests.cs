// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable Boolean column comparisons across execution paths.</summary>
public sealed class BooleanComparisonTests
{
    /// <summary>Batch filter and global count plan.</summary>
    private const string FilterPlan = SqlVectorizedFixture.FilteredAggregate;

    /// <summary>Rows spanning a full pair of batches and a tail.</summary>
    private const int RecordCount = 2305;

    /// <summary>Checks every Boolean pair, including unknown and null-safe cases.</summary>
    /// <param name="predicate">Comparison between Boolean columns.</param>
    /// <param name="count">Number of selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = b", 2)]
    [Arguments("a <> b", 2)]
    [Arguments("a < b", 1)]
    [Arguments("a <= b", 3)]
    [Arguments("a > b", 1)]
    [Arguments("a >= b", 3)]
    [Arguments("NOT (a = b)", 2)]
    [Arguments("a IS DISTINCT FROM b", 6)]
    [Arguments("a IS NOT DISTINCT FROM b", 3)]
    public async Task NullableTruthTable(string predicate, int count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", FilterPlan);
        await Assert.That(result).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Combines a prior selection with nullable Boolean pair comparisons.</summary>
    /// <param name="predicate">Boolean comparison.</param>
    /// <param name="count">Expected selected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = b", 1)]
    [Arguments("a IS DISTINCT FROM b", 4)]
    [Arguments("a IS NOT DISTINCT FROM b", 2)]
    public async Task PriorSelection(string predicate, int count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS n FROM t WHERE id >= 3 AND {predicate}", FilterPlan);
        await Assert.That(result).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Exercises validity masks across multiple batches and a partial tail.</summary>
    /// <param name="predicate">Boolean comparison.</param>
    /// <param name="count">Expected selected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = b", 513)]
    [Arguments("a IS DISTINCT FROM b", 1536)]
    [Arguments("a IS NOT DISTINCT FROM b", 769)]
    public async Task BatchBoundaries(string predicate, int count)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a BOOLEAN, b BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN false WHEN i % 3 = 1 THEN true ELSE NULL END, "
            + $"CASE WHEN (i // 3) % 3 = 0 THEN false WHEN (i // 3) % 3 = 1 THEN true ELSE NULL END FROM range({RecordCount}) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", FilterPlan);
        await Assert.That(result).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Does not lower mixed Boolean and non-Boolean column comparisons.</summary>
    /// <param name="predicate">Mixed-domain comparison.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = n")]
    [Arguments("n = a")]
    [Arguments("a = d")]
    [Arguments("d = a")]
    [Arguments("a = s")]
    [Arguments("s = a")]
    public async Task MixedDomainsFallBack(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo("!InvalidOperationException");
    }

    /// <summary>Creates all nine combinations of false, true and null.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a BOOLEAN, b BOOLEAN, n INTEGER, d DOUBLE, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0,false,false,0,0,'x'), (1,false,true,1,1,'x'), (2,false,NULL,0,0,'x'), "
            + "(3,true,false,1,1,'x'), (4,true,true,1,1,'x'), (5,true,NULL,1,1,'x'), "
            + "(6,NULL,false,0,0,'x'), (7,NULL,true,1,1,'x'), (8,NULL,NULL,0,0,'x')",
            CancellationToken.None);
        return database;
    }
}
