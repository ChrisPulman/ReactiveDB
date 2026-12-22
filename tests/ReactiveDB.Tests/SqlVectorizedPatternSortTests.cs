// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks LIKE filtering before vectorized ordering and pagination.</summary>
public sealed class SqlVectorizedPatternSortTests
{
    /// <summary>Rows spanning three full scan batches and one partial batch.</summary>
    private const int Records = 6145;

    /// <summary>Filtered full-sort plan for a direct projection.</summary>
    private const string SortPlan = "scan, filter, sort, projection";

    /// <summary>Filtered bounded-sort plan for a direct projection.</summary>
    private const string TopPlan = "scan, filter, top n, projection";

    /// <summary>LIKE selections preserve ordering and page boundaries across scan batches.</summary>
    /// <param name="sql">Query to execute on all three paths.</param>
    /// <param name="operators">Expected lowered plan.</param>
    /// <param name="count">Expected number of result rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE '%' ORDER BY s, id", SortPlan, 4916)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE 'a%' ORDER BY k NULLS LAST, id DESC", SortPlan, 2458)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE '%ta' ORDER BY s DESC, id", SortPlan, 2458)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE 'a____' ORDER BY k DESC NULLS FIRST, id", SortPlan, 1229)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE '%' ORDER BY id DESC LIMIT 25 OFFSET 2040", TopPlan, 25)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE 'a%' ORDER BY k NULLS LAST, id LIMIT 31 OFFSET 2040", TopPlan, 31)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE '%ta' ORDER BY s DESC, id LIMIT 17", TopPlan, 17)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE 'a____' ORDER BY id LIMIT 12 OFFSET 1225", TopPlan, 4)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE '%' ORDER BY id LIMIT 10 OFFSET 6000", TopPlan, 0)]
    [Arguments("SELECT id, s, k FROM t WHERE s LIKE 'missing%' ORDER BY id LIMIT 10", TopPlan, 0)]
    public async Task OrderedLikeMatchesRowEngine(string sql, string operators, int count)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        await Assert.That((sql, result.AsSpan().Count('\n'))).IsEqualTo((sql, count));
    }

    /// <summary>Creates nullable text and sort keys with repeated values and unique tie-breakers.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR, k INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN 'alpha' "
            + "WHEN i % 5 = 2 THEN 'alpine' WHEN i % 5 = 3 THEN 'beta' ELSE 'zeta' END, "
            + $"CASE WHEN i % 7 = 0 THEN NULL ELSE i % 11 END FROM range({Records}) r(i)",
            CancellationToken.None);
        return db;
    }
}
