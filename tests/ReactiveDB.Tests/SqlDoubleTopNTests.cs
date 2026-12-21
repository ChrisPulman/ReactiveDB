// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded DOUBLE ordering dispatch and row-engine equivalence.</summary>
public sealed class SqlDoubleTopNTests
{
    /// <summary>Input spans three physical scan batches.</summary>
    private const int Records = 5000;

    /// <summary>Bounded single-key lowering label.</summary>
    private const string OrderedPlan = "scan, top n, projection";

    /// <summary>Stable ties and independent null placement match the row engine across batches.</summary>
    /// <param name="direction">Ordering direction.</param>
    /// <param name="nulls">Null placement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ASC", "FIRST")]
    [Arguments("ASC", "LAST")]
    [Arguments("DESC", "FIRST")]
    [Arguments("DESC", "LAST")]
    public async Task NullableTiesAcrossBatches(string direction, string nulls)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id, d FROM double_order ORDER BY d {direction} NULLS {nulls} LIMIT 19 OFFSET 7";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, OrderedPlan);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("3");
    }

    /// <summary>Orders non-finite keys, decimal ties and values outside decimal range.</summary>
    /// <param name="direction">Sort direction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC")]
    [Arguments("DESC")]
    public async Task ExtendedDomain(string direction)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", default);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, CAST('NaN' AS DOUBLE)), (2, CAST('Infinity' AS DOUBLE)), (3, CAST('-Infinity' AS DOUBLE)), (4, 1e300), (5, -1e300), (6, 1), (7, 1.0000000000000002), (8, 0)",
            default);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT id, d FROM t ORDER BY d {direction} LIMIT 6", OrderedPlan);
    }

    /// <summary>Filtered and aliased ordering uses typed scans and scans every input batch before returning a page.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FilteredAliasDispatch()
    {
        var db = await CreateAsync();
        const string sql = "SELECT id, d AS key FROM double_order WHERE id >= 0 ORDER BY key DESC LIMIT 11 OFFSET 2049";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, top n, projection");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("3");
    }

    /// <summary>Offsets past the input and zero-sized pages preserve empty result semantics.</summary>
    /// <param name="page">Page clause.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("LIMIT 5 OFFSET 6000")]
    [Arguments("LIMIT 0 OFFSET 1")]
    public async Task EmptyPages(string page)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id, d FROM double_order ORDER BY d {page}";
        var expected = await SqlVectorizedFixture.RunAsync(db, sql, false, VectorExecution.Vector);
        await Assert.That(await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Vector)).IsEqualTo(expected);
        var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Ordering shapes report supported vector plans and preserve row-engine semantics.</summary>
    /// <param name="sql">Ordering query shape.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT id, d FROM double_order ORDER BY d", "scan, sort, projection")]
    [Arguments("SELECT id, d FROM double_order ORDER BY d, id LIMIT 10", OrderedPlan)]
    [Arguments("SELECT id, d + 1 AS key FROM double_order ORDER BY key LIMIT 10", "scan, top n, computed projection")]
    [Arguments("SELECT id, d FROM double_order ORDER BY d FETCH FIRST 10 ROWS WITH TIES", "scan, sort, projection")]
    public async Task OrderingPlans(string sql, string operators)
    {
        var db = await CreateAsync();
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
    }

    /// <summary>Creates nullable repeated fractional DOUBLE keys and distinct projected identities.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE double_order (id INTEGER, d DOUBLE)", default);
        _ = await db.ExecuteSqlAsync($"INSERT INTO double_order SELECT i, CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 17) * 0.25 END FROM range({Records}) r(i)", default);
        return db;
    }
}
