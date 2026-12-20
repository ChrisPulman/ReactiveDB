// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies arbitrary precision signed integer SQL behavior.</summary>
public sealed class SqlBigNumberTests
{
    /// <summary>Result column name.</summary>
    private const string Result = "result";

    /// <summary>Preserves exact values through casts and arithmetic.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Invariant result.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST('1234567890123456789012345678901234567890' AS BIGNUM)", "1234567890123456789012345678901234567890")]
    [Arguments("'-1234567890123456789012345678901234567890'::BIGNUM", "-1234567890123456789012345678901234567890")]
    [Arguments("'999999999999999999999999999999999999999'::BIGNUM + 1", "1000000000000000000000000000000000000000")]
    [Arguments("'1000000000000000000000000000000000000000'::BIGNUM - 1", "999999999999999999999999999999999999999")]
    [Arguments("'100000000000000000000'::BIGNUM * '100000000000000000000'::BIGNUM", "10000000000000000000000000000000000000000")]
    [Arguments("'-17'::BIGNUM // '5'::BIGNUM", "-3")]
    [Arguments("'-17'::BIGNUM % '5'::BIGNUM", "-2")]
    [Arguments("'42'::BIGNUM::INTEGER", "42")]
    [Arguments("'-9223372036854775808'::BIGNUM::BIGINT", "-9223372036854775808")]
    public async Task ExactResults(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT ({expression})::TEXT AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo(expected);
    }

    /// <summary>Propagates nulls and handles tolerant conversion failures.</summary>
    /// <param name="expression">Nullable SQL expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST(NULL AS BIGNUM)")]
    [Arguments("TRY_CAST('invalid' AS BIGNUM)")]
    [Arguments("TRY_CAST('1.25' AS BIGNUM)")]
    [Arguments("TRY_CAST('2147483648'::BIGNUM AS INTEGER)")]
    [Arguments("TRY_CAST('-9223372036854775809'::BIGNUM AS BIGINT)")]
    [Arguments("'7'::BIGNUM + NULL")]
    [Arguments("'7'::BIGNUM // '0'::BIGNUM")]
    [Arguments("'7'::BIGNUM % '0'::BIGNUM")]
    public async Task NullableResults(string expression)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>Compares signed integers beyond fixed width ranges exactly.</summary>
    /// <param name="expression">Comparison expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'1234567890123456789012345678901234567891'::BIGNUM > '1234567890123456789012345678901234567890'::BIGNUM")]
    [Arguments("'-1234567890123456789012345678901234567891'::BIGNUM < '-1234567890123456789012345678901234567890'::BIGNUM")]
    [Arguments("'-1234567890123456789012345678901234567890'::BIGNUM < 0")]
    [Arguments("'42'::BIGNUM = 42")]
    public async Task ExactComparison(string expression)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row[Result]!).IsTrue();
    }

    /// <summary>Retains the arbitrary precision type after arithmetic.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ArithmeticTypeInference()
    {
        var row = await new Database().Current.QuerySql("SELECT typeof('1234567890123456789012345678901234567890'::BIGNUM + 1) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo("BIGNUM");
    }
}
