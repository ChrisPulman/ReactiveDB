// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL type binding, chained conversions and conversion errors.</summary>
public sealed class SqlCastTests
{
    /// <summary>Checks fixed-point rounding and explicit result formatting.</summary>
    /// <param name="expression">Input expression.</param>
    /// <param name="expected">Expected SQL text.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("2.5::DOUBLE::DECIMAL(4,2)", "2.50")]
    [Arguments("'9007199254740991'::DOUBLE::BIGINT", "9007199254740991")]
    [Arguments("2::DECIMAL", "2.000")]
    [Arguments("2.5::DECIMAL()", "2.500")]
    [Arguments("2.5::DECIMAL(5)", "3")]
    [Arguments("2.5::DECIMAL(5,)", "3")]
    [Arguments("CAST(-2.555 AS NUMERIC(4, 2))", "-2.56")]
    [Arguments("'9.994'::DECIMAL(3, 2)", "9.99")]
    [Arguments("2.5::DOUBLE::INTEGER", "2")]
    [Arguments("'3.5'::FLOAT::INT", "4")]
    [Arguments("'1e2'::FLOAT8::INT4", "100")]
    [Arguments("CAST(1 < 2 AS VARCHAR)", "true")]
    [Arguments("'0'::BOOL", "false")]
    [Arguments("'t'::BOOL", "true")]
    [Arguments("1::BOOLEAN", "true")]
    [Arguments("0::BOOLEAN", "false")]
    [Arguments("TRUE::INT", "1")]
    [Arguments("CAST((1 = 1 OR FALSE) AS VARCHAR)", "true")]
    public async Task FormattedResults(string expression, string expected)
    {
        var sql = $"SELECT ({expression})::TEXT AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Converts invalid values to SQL null without discarding other rows.</summary>
    /// <param name="expression">Tolerant conversion.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TRY_CAST('NaN'::DOUBLE AS BIGINT)")]
    [Arguments("TRY_CAST('9223372036854775808'::DOUBLE AS BIGINT)")]
    [Arguments("TRY_CAST('Infinity'::DOUBLE AS DECIMAL)")]
    [Arguments("TRY_CAST('-Infinity'::DOUBLE AS DECIMAL)")]
    [Arguments("TRY_CAST('bad' AS BOOLEAN)")]
    [Arguments("TRY_CAST('bad' AS REAL)")]
    [Arguments("TRY_CAST('bad' AS DECIMAL)")]
    [Arguments("TRY_CAST(9.995 AS DECIMAL(3,2))")]
    [Arguments("TRY_CAST('Infinity'::DOUBLE AS INTEGER)")]
    [Arguments("TRY_CAST('-Infinity'::DOUBLE AS INTEGER)")]
    public async Task InvalidValueBecomesNull(string expression)
    {
        var sql = $"SELECT {expression} AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }

    /// <summary>Rejects strict failures and invalid type declarations.</summary>
    /// <param name="expression">Invalid conversion.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST('bad' AS INTEGER)")]
    [Arguments("128::TINYINT")]
    [Arguments("TRY_CAST(1 AS UNKNOWN_TYPE)")]
    [Arguments("CAST(1 INTEGER)")]
    [Arguments("CAST(1 AS DECIMAL(0))")]
    [Arguments("TRY_CAST(1 AS DECIMAL(39))")]
    [Arguments("CAST(1 AS NUMERIC(1, 2))")]
    [Arguments("1::DECIMAL(5,-1)")]
    [Arguments("1::DECIMAL(5,1,2)")]
    [Arguments("DATE '2024-02-30'")]
    [Arguments("1::")]
    public async Task InvalidConversionThrows(string expression)
    {
        var sql = $"SELECT {expression} AS result";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
