// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies strict conversion of extended integer operands.</summary>
public sealed class SqlExtendedIntegerOperandTests
{
    /// <summary>A positive integral test value.</summary>
    private const int Positive = 42;

    /// <summary>A negative integral test value.</summary>
    private const int Negative = -42;

    /// <summary>An integral decimal with a nonzero scale.</summary>
    private const decimal IntegralDecimal = 42.00M;

    /// <summary>A fractional decimal operand.</summary>
    private const decimal FractionalDecimal = 42.5M;

    /// <summary>A fractional double operand.</summary>
    private const double FractionalDouble = 42.5D;

    /// <summary>A fractional float operand.</summary>
    private const float FractionalFloat = 42.5F;

    /// <summary>An arbitrary precision value exceeding fixed-width integer ranges.</summary>
    private const string LargeInteger = "12345678901234567890123456789012345678901234567890";

    /// <summary>Preserves each supported integral numeric representation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AcceptsIntegralNumericOperands()
    {
        var large = BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture);
        (object Value, BigInteger Expected)[] cases =
        [
            ((sbyte)Negative, Negative),
            ((byte)Positive, Positive),
            ((short)Negative, Negative),
            ((ushort)Positive, Positive),
            (Negative, Negative),
            ((uint)Positive, Positive),
            ((long)Negative, Negative),
            (ulong.MaxValue, new BigInteger(ulong.MaxValue)),
            (Int128.MinValue, (BigInteger)Int128.MinValue),
            (UInt128.MaxValue, (BigInteger)UInt128.MaxValue),
            (large, large),
            (IntegralDecimal, Positive),
            (-IntegralDecimal, Negative),
            (ExactDecimal.Parse("42.000"), Positive),
            (ExactDecimal.Parse("-42.000"), Negative),
            ((double)Positive, Positive),
            ((double)Negative, Negative),
            ((float)Positive, Positive),
            ((float)Negative, Negative),
        ];

        foreach (var (value, expected) in cases)
        {
            await Assert.That(SqlBigNumber.RequireInteger(value)).IsEqualTo(expected);
        }
    }

    /// <summary>Rejects fractional, nonfinite, and nonnumeric operands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsNonIntegralOperands()
    {
        object[] cases =
        [
            FractionalDecimal,
            -FractionalDecimal,
            ExactDecimal.Parse("42.001"),
            ExactDecimal.Parse("-42.001"),
            FractionalDouble,
            -FractionalDouble,
            FractionalFloat,
            -FractionalFloat,
            double.NaN,
            double.PositiveInfinity,
            double.NegativeInfinity,
            float.NaN,
            float.PositiveInfinity,
            float.NegativeInfinity,
            true,
            false,
            "42",
            new object(),
        ];

        foreach (var value in cases)
        {
            await Assert.That(() => SqlBigNumber.RequireInteger(value)).Throws<FormatException>();
        }
    }
}
