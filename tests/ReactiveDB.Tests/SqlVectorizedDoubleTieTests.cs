// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped DOUBLE keys which compare equal despite different bits.</summary>
public sealed class SqlVectorizedDoubleTieTests
{
    /// <summary>The count of rows in each tied group.</summary>
    private const long ExpectedRows = 4;

    /// <summary>The count of non-null distinct values in each tied group.</summary>
    private const long ExpectedDistinct = 2;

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
    [Arguments("-5e-324", "5e-324", 0x8000000000000001UL, 0x0000000000000001UL)]
    [Arguments("5e-324", "-5e-324", 0x0000000000000001UL, 0x8000000000000001UL)]
    public async Task GroupedKeysRetainFirstBits(string first, string second, ulong firstBits, ulong secondBits)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, a INTEGER)", token);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t VALUES (CAST('{first}' AS DOUBLE), 1), (CAST('{second}' AS DOUBLE), 2), "
            + $"(CAST('{second}' AS DOUBLE), 2), (CAST('{first}' AS DOUBLE), NULL)", token);
        var source = await db.Current.QuerySql("SELECT d FROM t", token).ToArrayAsync(token);
        await Assert.That(BitConverter.DoubleToUInt64Bits((double)source[0]["d"]!)).IsEqualTo(firstBits);
        await Assert.That(BitConverter.DoubleToUInt64Bits((double)source[1]["d"]!)).IsEqualTo(secondBits);

        const string sql = "SELECT d, COUNT(*) AS rows, COUNT(DISTINCT a) AS distincts FROM t GROUP BY d";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        await CheckPathAsync(db, sql, false, VectorExecution.Vector, firstBits);
        await CheckPathAsync(db, sql, true, VectorExecution.Scalar, firstBits);
        await CheckPathAsync(db, sql, true, VectorExecution.Vector, firstBits);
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
            await Assert.That(BitConverter.DoubleToUInt64Bits((double)rows[0]["d"]!)).IsEqualTo(expectedBits);
            await Assert.That(rows[0]["rows"]).IsEqualTo(ExpectedRows);
            await Assert.That(rows[0]["distincts"]).IsEqualTo(ExpectedDistinct);
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
