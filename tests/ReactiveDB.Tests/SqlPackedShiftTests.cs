// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL shifts on packed bit values.</summary>
public sealed class SqlPackedShiftTests
{
    /// <summary>Shifts fixed-width values across byte boundaries and discards overflowing bits.</summary>
    /// <param name="expression">The SQL shift expression.</param>
    /// <param name="expected">The expected bit sequence.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST('101' AS BIT) << 0", "101")]
    [Arguments("CAST('101' AS BIT) >> 0", "101")]
    [Arguments("CAST('101' AS BIT) << 1", "010")]
    [Arguments("CAST('101' AS BIT) >> 1", "010")]
    [Arguments("CAST('100000001' AS BIT) << 1", "000000010")]
    [Arguments("CAST('100000001' AS BIT) >> 1", "010000000")]
    [Arguments("CAST('100000001' AS BIT) << 8", "100000000")]
    [Arguments("CAST('100000001' AS BIT) >> 8", "000000001")]
    [Arguments("CAST('101' AS BIT) << 3", "000")]
    [Arguments("CAST('101' AS BIT) >> 4", "000")]
    [Arguments("CAST('101' AS BIT) << 9223372036854775807", "000")]
    [Arguments("CAST('101' AS BIT) >> 9223372036854775807", "000")]
    [Arguments("CAST('' AS BIT) << 1", "")]
    [Arguments("CAST('' AS BIT) >> 0", "")]
    public async Task ShiftRetainsWidth(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(BitString.Parse(expected));
    }

    /// <summary>Propagates null before validating either shift operand.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ShiftPropagatesNull()
    {
        const string sql = "SELECT CAST(NULL AS BIT) << 1 AS left_source, CAST(NULL AS BIT) >> 1 AS right_source, "
            + "CAST('1' AS BIT) << NULL AS left_count, CAST('1' AS BIT) >> NULL AS right_count, "
            + "CAST(NULL AS BIT) << 'invalid' AS null_with_invalid_count, 'invalid' >> NULL AS invalid_with_null_count";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Rejects negative counts and operands of incompatible types.</summary>
    /// <param name="sql">The invalid query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT CAST('101' AS BIT) << -1")]
    [Arguments("SELECT CAST('101' AS BIT) >> -1")]
    [Arguments("SELECT CAST('101' AS BIT) << '1'")]
    [Arguments("SELECT CAST('101' AS BIT) >> 1.5")]
    [Arguments("SELECT '101' << 1")]
    [Arguments("SELECT 1 >> CAST('1' AS BIT)")]
    public async Task InvalidShiftsThrow(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
