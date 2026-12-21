// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks membership filtering before vectorized ordering and pagination.</summary>
public sealed class SqlVectorizedMembershipOrderTests
{
    /// <summary>Rows spanning two full scan batches and a partial third batch.</summary>
    private const int Records = 5000;

    /// <summary>Expected count marker for an unbounded nonempty result.</summary>
    private const int Nonempty = -1;

    /// <summary>Full-sort plan for a direct projection.</summary>
    private const string SortPlan = "scan, filter, sort, projection";

    /// <summary>Bounded-sort plan for a direct projection.</summary>
    private const string TopPlan = "scan, filter, top n, projection";

    /// <summary>Full-sort plan for a computed projection.</summary>
    private const string ComputedSortPlan = "scan, filter, sort, computed projection";

    /// <summary>Bounded-sort plan for a computed projection.</summary>
    private const string ComputedTopPlan = "scan, filter, top n, computed projection";

    /// <summary>Membership predicates retain SQL null semantics when ordering and paging.</summary>
    /// <param name="sql">Query under test.</param>
    /// <param name="operators">Expected lowering.</param>
    /// <param name="count">Expected output count or the nonempty marker.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id, k FROM t WHERE k IN (1, 3, 3, NULL) ORDER BY k, id", SortPlan, Nonempty)]
    [Arguments("SELECT id, k FROM t WHERE k IN (1, 3, 3, NULL) ORDER BY k DESC, id LIMIT 17 OFFSET 19", TopPlan, 17)]
    [Arguments("SELECT id, k FROM t WHERE k NOT IN (1, 3) ORDER BY k NULLS LAST, id LIMIT 23 OFFSET 2040", TopPlan, 23)]
    [Arguments("SELECT id FROM t WHERE k NOT IN (1, NULL) ORDER BY id LIMIT 7", TopPlan, 0)]
    [Arguments("SELECT id, s FROM t WHERE s IN ('a', 'b') ORDER BY s DESC, id LIMIT 19 OFFSET 9", TopPlan, 19)]
    [Arguments("SELECT id, d FROM t WHERE d IN (0.5, 1.5, NULL) ORDER BY d, id", SortPlan, Nonempty)]
    [Arguments("SELECT id, d + 1 AS value FROM t WHERE k IN (1, 2, 4) ORDER BY value, id", ComputedSortPlan, Nonempty)]
    [Arguments("SELECT id, d + 1 AS value FROM t WHERE k IN (1, 2, 4) ORDER BY value DESC, id LIMIT 11 OFFSET 1500", ComputedTopPlan, 11)]
    [Arguments("SELECT id, d + 1 AS value FROM t WHERE s NOT IN ('z', NULL) ORDER BY value LIMIT 9 OFFSET 2", ComputedTopPlan, 0)]
    [Arguments("SELECT id, d + 1 AS value FROM t WHERE d IN (0.5, 1.5) ORDER BY id LIMIT 13 OFFSET 17", ComputedTopPlan, 13)]
    [Arguments("SELECT id FROM t WHERE k IN (1, 3) ORDER BY id LIMIT 5 OFFSET 9000", TopPlan, 0)]
    public async Task OrderedMembershipMatchesRowEngine(string sql, string operators, int count)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        var actual = result.AsSpan().Count('\n');
        if (count == Nonempty)
        {
            await Assert.That(actual).IsGreaterThan(0);
        }
        else
        {
            await Assert.That((sql, actual)).IsEqualTo((sql, count));
        }
    }

    /// <summary>Creates repeated values, nulls and unique tie-breakers across several batches.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, d DOUBLE, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE i % 7 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 7) * 0.5 END, "
            + $"CASE WHEN i % 5 = 0 THEN NULL WHEN i % 2 = 0 THEN 'a' ELSE 'b' END FROM range({Records}) r(i)",
            CancellationToken.None);
        return db;
    }
}
