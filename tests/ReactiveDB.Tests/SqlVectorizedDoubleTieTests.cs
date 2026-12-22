// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped DOUBLE keys with distinct bit patterns.</summary>
public sealed class SqlVectorizedDoubleTieTests
{
    /// <summary>The count of rows in each tied group.</summary>
    private const long ExpectedRows = 4;

    /// <summary>The count of non-null distinct values in each tied group.</summary>
    private const long ExpectedDistinct = 2;

    /// <summary>The number of groups and rows per group for opposite subnormal keys.</summary>
    private const int SubnormalCount = 2;

    /// <summary>The value associated with the second subnormal key.</summary>
    private const int SecondValue = 2;

    /// <summary>The grouped key column name.</summary>
    private const string KeyColumn = "d";

    /// <summary>The grouped row count column name.</summary>
    private const string RowsColumn = "rows";

    /// <summary>The distinct count column name.</summary>
    private const string DistinctsColumn = "distincts";

    /// <summary>Tied keys retain the first representative and share distinct aggregate state on every path.</summary>
    /// <param name="first">First DOUBLE literal, also the expected representative.</param>
    /// <param name="second">A bit-different DOUBLE literal in the same comparison group.</param>
    /// <param name="firstBits">Expected bits of the first key.</param>
    /// <param name="secondBits">Expected bits of the second key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1.0000000000000001e-28", "1e-28", 0x3a1fb0f6be50601aUL, 0x3a1fb0f6be506019UL)]
    [Arguments("1e-28", "1.0000000000000001e-28", 0x3a1fb0f6be506019UL, 0x3a1fb0f6be50601aUL)]
    [Arguments("-0.0", "0.0", 0x8000000000000000UL, 0x0000000000000000UL)]
    [Arguments("0.0", "-0.0", 0x0000000000000000UL, 0x8000000000000000UL)]
    public async Task GroupedKeysRetainFirstBits(string first, string second, ulong firstBits, ulong secondBits)
    {
        var db = await CreateDatabaseAsync(first, second);
        var token = CancellationToken.None;
        var source = await db.Current.QuerySql("SELECT d FROM t", token).ToArrayAsync(token);
        await Assert.That(BitConverter.DoubleToUInt64Bits((double)source[0][KeyColumn]!)).IsEqualTo(firstBits);
        await Assert.That(BitConverter.DoubleToUInt64Bits((double)source[1][KeyColumn]!)).IsEqualTo(secondBits);

        const string sql = "SELECT d, COUNT(*) AS rows, COUNT(DISTINCT a) AS distincts FROM t GROUP BY d";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await CheckPathAsync(db, sql, false, VectorExecution.Vector, firstBits);
        await CheckPathAsync(db, sql, true, VectorExecution.Scalar, firstBits);
        await CheckPathAsync(db, sql, true, VectorExecution.Vector, firstBits);
    }

    /// <summary>Opposite subnormal values form separate groups on every execution path.</summary>
    /// <param name="first">First subnormal literal.</param>
    /// <param name="second">Second subnormal literal.</param>
    /// <param name="firstBits">Expected bits of the first key.</param>
    /// <param name="secondBits">Expected bits of the second key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-5e-324", "5e-324", 0x8000000000000001UL, 0x0000000000000001UL)]
    [Arguments("5e-324", "-5e-324", 0x0000000000000001UL, 0x8000000000000001UL)]
    public async Task SubnormalKeysRemainDistinct(string first, string second, ulong firstBits, ulong secondBits)
    {
        var db = await CreateDatabaseAsync(first, second);

        const string sql = "SELECT d, COUNT(*) AS rows, COUNT(a) AS present, COUNT(DISTINCT a) AS distincts, "
            + "MIN(a) AS lo, MAX(a) AS hi FROM t GROUP BY d";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await CheckSubnormalPathAsync(db, sql, false, VectorExecution.Vector, firstBits, secondBits);
        await CheckSubnormalPathAsync(db, sql, true, VectorExecution.Scalar, firstBits, secondBits);
        await CheckSubnormalPathAsync(db, sql, true, VectorExecution.Vector, firstBits, secondBits);
    }

    /// <summary>Creates the input with two values and a null aggregate input.</summary>
    /// <param name="first">First DOUBLE literal.</param>
    /// <param name="second">Second DOUBLE literal.</param>
    /// <returns>A populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync(string first, string second)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, a INTEGER)", token);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t VALUES (CAST('{first}' AS DOUBLE), 1), (CAST('{second}' AS DOUBLE), 2), "
            + $"(CAST('{second}' AS DOUBLE), 2), (CAST('{first}' AS DOUBLE), NULL)", token);
        return db;
    }

    /// <summary>Checks both subnormal groups and their reductions for one execution path.</summary>
    /// <param name="db">Database under test.</param>
    /// <param name="sql">Grouped query.</param>
    /// <param name="lowered">Whether to enable lowering.</param>
    /// <param name="mode">Lowered execution mode.</param>
    /// <param name="firstBits">Expected first key bits.</param>
    /// <param name="secondBits">Expected second key bits.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckSubnormalPathAsync(Database db, string sql, bool lowered, VectorExecution mode, ulong firstBits, ulong secondBits)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(SubnormalCount);
            var firstIndex = Array.FindIndex(rows, row => BitConverter.DoubleToUInt64Bits((double)row[KeyColumn]!) == firstBits);
            var secondIndex = Array.FindIndex(rows, row => BitConverter.DoubleToUInt64Bits((double)row[KeyColumn]!) == secondBits);
            await Assert.That(firstIndex >= 0).IsTrue();
            await Assert.That(secondIndex >= 0).IsTrue();
            await Assert.That(rows[firstIndex][RowsColumn]).IsEqualTo((long)SubnormalCount);
            await Assert.That(rows[secondIndex][RowsColumn]).IsEqualTo((long)SubnormalCount);
            await Assert.That(rows[firstIndex]["present"]).IsEqualTo(1L);
            await Assert.That(rows[secondIndex]["present"]).IsEqualTo((long)SubnormalCount);
            await Assert.That(rows[firstIndex][DistinctsColumn]).IsEqualTo(1L);
            await Assert.That(rows[secondIndex][DistinctsColumn]).IsEqualTo(1L);
            await Assert.That(rows[firstIndex]["lo"]).IsEqualTo(1);
            await Assert.That(rows[firstIndex]["hi"]).IsEqualTo(1);
            await Assert.That(rows[secondIndex]["lo"]).IsEqualTo(SecondValue);
            await Assert.That(rows[secondIndex]["hi"]).IsEqualTo(SecondValue);
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Checks the representative and reductions without formatting away floating bits.</summary>
    /// <param name="db">Database under test.</param>
    /// <param name="sql">Grouped query.</param>
    /// <param name="lowered">Whether to enable lowering.</param>
    /// <param name="mode">Lowered execution mode.</param>
    /// <param name="expectedBits">Expected first representative bits.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPathAsync(Database db, string sql, bool lowered, VectorExecution mode, ulong expectedBits)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(BitConverter.DoubleToUInt64Bits((double)rows[0][KeyColumn]!)).IsEqualTo(expectedBits);
            await Assert.That(rows[0][RowsColumn]).IsEqualTo(ExpectedRows);
            await Assert.That(rows[0][DistinctsColumn]).IsEqualTo(ExpectedDistinct);
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
