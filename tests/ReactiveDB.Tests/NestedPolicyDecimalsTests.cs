// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decimal declarations and conversion errors in nested casts.</summary>
public sealed class NestedPolicyDecimalsTests
{
    /// <summary>Rejects oversized decimal parameters even for a tolerant cast.</summary>
    /// <param name="sql">The cast with an invalid declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT CAST(struct_pack(field := '1') AS STRUCT(field DECIMAL(2147483648,2)))")]
    [Arguments("SELECT TRY_CAST(struct_pack(field := '1') AS STRUCT(field DECIMAL(2147483648,2)))")]
    [Arguments("SELECT CAST(struct_pack(field := '1') AS STRUCT(field DECIMAL(10,2147483648)))")]
    [Arguments("SELECT TRY_CAST(struct_pack(field := '1') AS STRUCT(field DECIMAL(10,2147483648)))")]
    public async Task Cast_OversizedDecimalParameter_ThrowsFormatException(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Reports the field path for an invalid decimal value.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Cast_InvalidNestedDecimal_ReportsFieldPath()
    {
        const string sql = "SELECT CAST(struct_pack(field := 'bad') AS STRUCT(field DECIMAL(10,2)))";
        var error = await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.field.");
    }
}
