// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies finite classifications for extended integer SQL values.</summary>
public sealed class SqlExtendedFiniteTests
{
    /// <summary>Number of decimal digits in a value beyond the double range.</summary>
    private const int HugeDigits = 400;

    /// <summary>Checks fixed and arbitrary precision values without converting them to floating point.</summary>
    /// <param name="expression">The SQL integer expression.</param>
    /// <param name="negative">Whether the value is negative.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'0'::UHUGEINT", false)]
    [Arguments("'340282366920938463463374607431768211455'::UHUGEINT", false)]
    [Arguments("'0'::BIGNUM", false)]
    [Arguments("'1234567890123456789012345678901234567890'::BIGNUM", false)]
    [Arguments("'-1234567890123456789012345678901234567890'::BIGNUM", true)]
    public async Task ExtendedIntegerClassification(string expression, bool negative)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT isfinite({expression}) AS finite, isinf({expression}) AS infinite, isnan({expression}) AS nan, signbit({expression}) AS negative",
            CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["finite"]!).IsTrue();
        await Assert.That((bool)row["infinite"]!).IsFalse();
        await Assert.That((bool)row["nan"]!).IsFalse();
        await Assert.That(row["negative"]).IsEqualTo(negative);
    }

    /// <summary>Classifies integers outside the double range as finite while preserving their sign.</summary>
    /// <param name="negative">Whether to use the negative integer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HugeBigNumberClassification(bool negative)
    {
        var digits = new string('9', HugeDigits);
        var expression = $"'{(negative ? "-" : string.Empty)}{digits}'::BIGNUM";
        var row = await new Database().Current.QuerySql(
            $"SELECT isfinite({expression}) AS finite, isinf({expression}) AS infinite, isnan({expression}) AS nan, signbit({expression}) AS negative",
            CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["finite"]!).IsTrue();
        await Assert.That((bool)row["infinite"]!).IsFalse();
        await Assert.That((bool)row["nan"]!).IsFalse();
        await Assert.That(row["negative"]).IsEqualTo(negative);
    }

    /// <summary>Converts extended integers to double for neighboring floating-point results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NextAfterUsesDouble()
    {
        var digits = new string('9', HugeDigits);
        var row = await new Database().Current.QuerySql(
            "SELECT nextafter('1'::UHUGEINT, '2'::UHUGEINT) AS unsigned_next, "
            + "nextafter('-1'::BIGNUM, '0'::BIGNUM) AS signed_next, "
            + $"nextafter('{digits}'::BIGNUM, 0) AS positive_huge, "
            + $"nextafter('-{digits}'::BIGNUM, 0) AS negative_huge",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["unsigned_next"]).IsEqualTo(double.BitIncrement(1D));
        await Assert.That(row["signed_next"]).IsEqualTo(double.BitIncrement(-1D));
        await Assert.That(row["positive_huge"]).IsEqualTo(double.MaxValue);
        await Assert.That(row["negative_huge"]).IsEqualTo(-double.MaxValue);
    }
}
