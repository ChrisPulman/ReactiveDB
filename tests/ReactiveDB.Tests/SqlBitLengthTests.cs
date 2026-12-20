// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies logical and packed BIT measurements.</summary>
public sealed class SqlBitLengthTests
{
    /// <summary>Measures partial bytes without counting padding as logical bits.</summary>
    /// <param name="digits">Binary digits.</param>
    /// <param name="length">Logical length.</param>
    /// <param name="bytes">Packed byte count.</param>
    /// <param name="ones">Population count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", 0L, 0L, 0L)]
    [Arguments("1", 1L, 1L, 1L)]
    [Arguments("101010101", 9L, 2L, 5L)]
    [Arguments("000000000", 9L, 2L, 0L)]
    [Arguments("11111111", 8L, 1L, 8L)]
    public async Task PackedMeasurements(string digits, long length, long bytes, long ones)
    {
        var sql = $"SELECT LENGTH(b) AS l, BIT_LENGTH(b) AS bl, OCTET_LENGTH(b) AS o, BIT_COUNT(b) AS c FROM (SELECT CAST('{digits}' AS BIT) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["l"]).IsEqualTo((object)length);
        await Assert.That(row["bl"]).IsEqualTo((object)length);
        await Assert.That(row["o"]).IsEqualTo((object)bytes);
        await Assert.That(row["c"]).IsEqualTo((object)ones);
    }

    /// <summary>Propagates null operands through every measurement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullMeasurements()
    {
        const string sql = "SELECT LENGTH(b) AS l, BIT_LENGTH(b) AS bl, OCTET_LENGTH(b) AS o, BIT_COUNT(b) AS c FROM (SELECT CAST(NULL AS BIT) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["l"]).IsNull();
        await Assert.That(row["bl"]).IsNull();
        await Assert.That(row["o"]).IsNull();
        await Assert.That(row["c"]).IsNull();
    }
}
