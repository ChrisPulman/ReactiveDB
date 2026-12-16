// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bitwise aggregate behavior.</summary>
public sealed class BitAggregateTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected value three.</summary>
    private const int Three = 3;

    /// <summary>Expected value four.</summary>
    private const int Four = 4;

    /// <summary>Checks grouped reductions, distinct, filters and series input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grouped()
    {
        const long seven = 7;
        const string sql = "SELECT bit_and(i), bit_or(i), bit_xor(i), bit_xor(DISTINCT i), bit_or(i) FILTER (WHERE i > 2) FROM range(4,0,-1) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L, seven, (long)Four, (long)Four, seven]]);
        await GroupingAssertions.CheckAsync("SELECT bit_and(v), bit_or(v), bit_xor(v) FROM (VALUES (NULL),(1),(3)) t(v)", [[1, Three, Two]]);
        await GroupingAssertions.CheckAsync("SELECT bit_and(v), bit_or(v), bit_xor(v) FROM (VALUES (NULL)) t(v)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT bit_xor(DISTINCT v), bit_xor(v) FILTER (WHERE v > 1) FROM (VALUES (1),(1),(2)) t(v)", [[Three, Two]]);
    }

    /// <summary>Checks all supported integer widths and list reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Lists()
    {
        const string sql = "SELECT list_bit_and([CAST(-1 AS TINYINT),CAST(3 AS TINYINT)]), "
            + "list_bit_or([CAST(1 AS UTINYINT),CAST(2 AS UTINYINT)]), "
            + "list_bit_xor([CAST(-1 AS SMALLINT),CAST(3 AS SMALLINT)]), "
            + "list_bit_or([CAST(1 AS USMALLINT),CAST(2 AS USMALLINT)]), "
            + "list_bit_and([CAST(-1 AS INTEGER),CAST(3 AS INTEGER)]), "
            + "list_bit_or([CAST(1 AS UINTEGER),CAST(2 AS UINTEGER)]), "
            + "list_bit_xor([CAST(-1 AS BIGINT),CAST(3 AS BIGINT)]), "
            + "list_bit_or([CAST(1 AS UBIGINT),CAST(2 AS UBIGINT)]), "
            + "list_bit_and([CAST(-1 AS HUGEINT),CAST(3 AS HUGEINT)]), "
            + "list_aggregate([1,NULL,2], 'bit_or'), list_bit_xor([]), list_bit_and(NULL), list_bit_or([1,CAST(2 AS HUGEINT)])";
        await GroupingAssertions.CheckAsync(sql, [[(sbyte)Three, (byte)Three, (short)-Four, (ushort)Three, Three, (uint)Three, -(long)Four,
            (ulong)Three, (Int128)Three, Three, null, null, (Int128)Three]]);
    }

    /// <summary>Checks frame recomputation and excluded rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT bit_or(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS v FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[1L], [(long)Three], [(long)Three]]);
        const string excluded = "SELECT bit_or(i) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) FROM range(1,4) t(i)";
        await GroupingAssertions.CheckAsync(excluded, [[null], [1L], [(long)Three]]);
    }

    /// <summary>Promotes mixed signed and unsigned integer widths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedWidths()
    {
        const string sql = "SELECT list_bit_or([CAST(1 AS TINYINT),CAST(2 AS UTINYINT)]), "
            + "list_bit_or([CAST(1 AS SMALLINT),CAST(2 AS USMALLINT)]), "
            + "list_bit_or([CAST(1 AS INTEGER),CAST(2 AS UINTEGER)]), "
            + "list_bit_or([CAST(1 AS BIGINT),CAST(2 AS UBIGINT)]), "
            + "list_bit_or([CAST(1 AS SMALLINT),CAST(2 AS TINYINT)]), "
            + "list_bit_or([CAST(1 AS UTINYINT),CAST(2 AS USMALLINT)]), "
            + "list_bit_or([CAST(1 AS USMALLINT),CAST(2 AS UINTEGER)]), "
            + "list_bit_or([CAST(1 AS UINTEGER),CAST(2 AS UBIGINT)]), "
            + "list_bit_or([CAST(1 AS BIGINT),CAST(2 AS HUGEINT)])";
        await GroupingAssertions.CheckAsync(sql, [[(short)Three, Three, (long)Three, (Int128)Three, (short)Three,
            (ushort)Three, (uint)Three, (ulong)Three, (Int128)Three]]);
    }

    /// <summary>Rejects non-integral operands even for singleton inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT list_bit_and([1.5])", "SELECT list_bit_or(['x'])", "SELECT bit_xor(v) FROM (VALUES (true)) t(v)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
