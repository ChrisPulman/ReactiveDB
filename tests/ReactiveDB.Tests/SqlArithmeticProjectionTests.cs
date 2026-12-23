// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic predicates shared with computed projections.</summary>
public sealed class SqlArithmeticProjectionTests
{
    /// <summary>Input spanning two full batches and a tail.</summary>
    private const int RowsWithTail = 4101;

    /// <summary>Expected computed value at the page boundary.</summary>
    private const long FirstPageValue = 2048L;

    /// <summary>Expected doubled value at the page boundary.</summary>
    private const long FirstDoubled = 4096L;

    /// <summary>Lowering label for the shared filter and projection.</summary>
    private const string Plan = "scan, filter, computed projection";

    /// <summary>Computed result column.</summary>
    private const string ValueColumn = "v";

    /// <summary>Checks empty inputs and paging across the first scan boundary.</summary>
    /// <param name="count">Input record count.</param>
    /// <param name="expectedCount">Expected output page size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 0)]
    [Arguments(2048, 1)]
    [Arguments(RowsWithTail, 5)]
    public async Task SharedExpressionWithOffset(int count, int expectedCount)
    {
        var db = await FixtureAsync(count);
        const string sql = "SELECT a + 1 AS v, (a + 1) * 2 AS doubled FROM t WHERE a + 1 > 0 LIMIT 5 OFFSET 2047";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(expectedCount);
        if (expectedCount == 0)
        {
            return;
        }

        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(FirstPageValue);
        await Assert.That(rows[0]["doubled"]).IsEqualTo(FirstDoubled);
    }

    /// <summary>Checks selection and offset within the final partial scan batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedExpressionAtTail()
    {
        var db = await FixtureAsync(RowsWithTail);
        const string sql = "SELECT a + 1 AS v FROM t WHERE a + 1 > 4095 LIMIT 3 OFFSET 3";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        const int expectedRows = 3;
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(expectedRows);
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const long first = 4099L;
        const long last = 4101L;
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(first);
        await Assert.That(rows[expectedRows - 1][ValueColumn]).IsEqualTo(last);
    }

    /// <summary>Does not evaluate projected overflow on rows excluded by an arithmetic predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcludedOverflowIsNotProjected()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a BIGINT, keep INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (9223372036854775807, 0), (5, 1)", token);
        const string sql = "SELECT a + 1 AS v FROM t WHERE keep + 1 = 2";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, token).SingleAsync();
        const long expected = 6L;
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
    }

    /// <summary>Creates a sequential table for batch-boundary checks.</summary>
    /// <param name="count">Number of source rows.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> FixtureAsync(int count)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a BIGINT)", token);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i FROM range({count.ToString(CultureInfo.InvariantCulture)}) r(i)", token);
        return db;
    }
}
