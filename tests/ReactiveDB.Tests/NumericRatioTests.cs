// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks correctly rounded floating division of arbitrary precision integers.</summary>
public sealed class NumericRatioTests
{
    /// <summary>Double casts and mathematical operands use the same correctly rounded value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FloatingCasts()
    {
        const string digits = "340282366920938463463374607431768211455";
        const string sql = $"SELECT '{digits}'::BIGNUM::DOUBLE AS wide, '1'::BIGNUM::FLOAT AS small";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["wide"]).IsEqualTo(double.Parse(digits, CultureInfo.InvariantCulture));
        await Assert.That(row["small"]).IsEqualTo(1F);
    }

    /// <summary>Floating inputs retain ordinary division semantics in both orders.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedRatios()
    {
        const double half = 0.5D;
        await GroupingAssertions.CheckAsync("SELECT 1::BIGNUM / 2::DOUBLE, 1::DOUBLE / 2::BIGNUM", [[half, half]]);
        await GroupingAssertions.CheckAsync("SELECT 1::BIGNUM / 2.0, 1.0 / 2::BIGNUM", [[half, half]]);
    }

    /// <summary>Checks finite ratios whose operands individually overflow DOUBLE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HugeOperands()
    {
        const int exponent = 400;
        const int radix = 10;
        const int two = 2;
        const double half = 0.5D;
        var magnitude = BigInteger.Pow(radix, exponent);
        await CheckAsync(magnitude, magnitude * two, half);
        await CheckAsync(magnitude, magnitude, 1D);
        await CheckAsync(-magnitude, magnitude * two, -half);
        await CheckAsync(magnitude, -magnitude * two, -half);
        await CheckAsync(-magnitude, -magnitude, 1D);
        await CheckAsync(BigInteger.Zero, -magnitude, -0D);
    }

    /// <summary>Checks shortcuts for widely separated magnitudes and near-equal large operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MagnitudeShortcuts()
    {
        const int exponent = 1200;
        const int three = 3;
        const double third = 1D / three;
        var magnitude = BigInteger.One << exponent;
        await CheckAsync(magnitude, BigInteger.One, double.PositiveInfinity);
        await CheckAsync(BigInteger.One, magnitude, 0D);
        await CheckAsync(magnitude, BigInteger.Zero, double.PositiveInfinity);
        await CheckAsync(BigInteger.One, new(three), third);
        await CheckAsync(magnitude, magnitude + 1, 1D);
    }

    /// <summary>Checks halfway rounding selects the even significand near one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TiesToEven()
    {
        const int significandBits = 53;
        const int three = 3;
        const double upperEven = 1.0000000000000004D;
        var denominator = BigInteger.One << significandBits;
        await CheckAsync(denominator + 1, denominator, 1D);
        await CheckAsync(denominator + three, denominator, upperEven);
        await CheckAsync(-(denominator + 1), denominator, -1D);
    }

    /// <summary>Checks subnormal halfway rounding and signed underflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SubnormalBoundaries()
    {
        const int halfwayExponent = 1075;
        const int three = 3;
        const double two = 2D;
        var denominator = BigInteger.One << halfwayExponent;
        await CheckAsync(BigInteger.One, denominator, 0D);
        await CheckAsync(-BigInteger.One, denominator, -0D);
        await CheckAsync(new(three), denominator, two * double.Epsilon);
        await CheckAsync(BigInteger.One, denominator >> 1, double.Epsilon);
    }

    /// <summary>Checks the largest finite value and its overflow midpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumFiniteBoundary()
    {
        const int significandBits = 53;
        const int scale = 971;
        var maximum = ((BigInteger.One << significandBits) - 1) << scale;
        var halfUlp = BigInteger.One << (scale - 1);
        await CheckAsync(maximum, BigInteger.One, double.MaxValue);
        await CheckAsync(maximum + halfUlp - 1, BigInteger.One, double.MaxValue);
        await CheckAsync(maximum + halfUlp, BigInteger.One, double.PositiveInfinity);
    }

    /// <summary>Preserves IEEE zero-divisor behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroDivisors()
    {
        await CheckAsync(BigInteger.One, BigInteger.Zero, double.PositiveInfinity);
        await CheckAsync(-BigInteger.One, BigInteger.Zero, double.NegativeInfinity);
        await CheckAsync(BigInteger.Zero, BigInteger.Zero, double.NaN);
    }

    /// <summary>Checks result declaration and exact rounded bits for one rational input.</summary>
    /// <param name="numerator">Signed numerator.</param>
    /// <param name="denominator">Signed denominator.</param>
    /// <param name="expected">Expected DOUBLE value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(BigInteger numerator, BigInteger denominator, double expected)
    {
        var left = numerator.ToString(CultureInfo.InvariantCulture);
        var right = denominator.ToString(CultureInfo.InvariantCulture);
        var expression = $"CAST('{left}' AS BIGNUM) / CAST('{right}' AS BIGNUM)";
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(row["kind"]).IsEqualTo("DOUBLE");
        if (double.IsNaN(expected))
        {
            await Assert.That(double.IsNaN((double)row["value"]!)).IsTrue();
        }
        else
        {
            await Assert.That(BitConverter.DoubleToInt64Bits((double)row["value"]!)).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
        }
    }
}
