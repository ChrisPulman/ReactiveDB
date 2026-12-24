// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies Arrow decimal metadata and exact value conversion.</summary>
public sealed class ArrowDecimalTypeTests
{
    /// <summary>The 32-bit storage width.</summary>
    private const int Width32 = 32;

    /// <summary>The 64-bit storage width.</summary>
    private const int Width64 = 64;

    /// <summary>The 128-bit storage width.</summary>
    private const int Width128 = 128;

    /// <summary>The 256-bit storage width.</summary>
    private const int Width256 = 256;

    /// <summary>The maximum precision for 32-bit storage.</summary>
    private const int Precision32 = 9;

    /// <summary>The maximum precision for 64-bit storage.</summary>
    private const int Precision64 = 18;

    /// <summary>The maximum precision for 128-bit storage.</summary>
    private const int Precision128 = 38;

    /// <summary>The maximum precision for 256-bit storage.</summary>
    private const int Precision256 = 76;

    /// <summary>The radix used for decimal precision.</summary>
    private const int DecimalRadix = 10;

    /// <summary>The maximum scale encoded by System.Decimal.</summary>
    private const int DecimalMaximumScale = 28;

    /// <summary>The scale of the fractional test value.</summary>
    private const int TrailingZeroScale = 4;

    /// <summary>The coefficient of the fractional test value.</summary>
    private const int FractionalCoefficient = 12_300;

    /// <summary>A fractional value with significant trailing zeros.</summary>
    private const decimal FractionalValue = 1.2300M;

    /// <summary>The smallest positive value representable by System.Decimal.</summary>
    private const decimal SmallestDecimal = 0.0000000000000000000000000001M;

    /// <summary>Accepts the minimum and maximum precision for each supported width.</summary>
    /// <param name="width">The storage width.</param>
    /// <param name="maximumPrecision">The largest precision for the width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Width32, Precision32)]
    [Arguments(Width64, Precision64)]
    [Arguments(Width128, Precision128)]
    [Arguments(Width256, Precision256)]
    public async Task Constructor_SupportedWidths_AcceptsPrecisionBoundaries(int width, int maximumPrecision)
    {
        var minimum = new ArrowDecimalType(1, 0, width);
        var maximum = new ArrowDecimalType(maximumPrecision, 0, width);
        await Assert.That(minimum.Precision).IsEqualTo(1);
        await Assert.That(maximum.Precision).IsEqualTo(maximumPrecision);
        await Assert.That(maximum.BitWidth).IsEqualTo(width);
    }

    /// <summary>Rejects precision outside the range of each supported width.</summary>
    /// <param name="width">The storage width.</param>
    /// <param name="maximumPrecision">The largest precision for the width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Width32, Precision32)]
    [Arguments(Width64, Precision64)]
    [Arguments(Width128, Precision128)]
    [Arguments(Width256, Precision256)]
    public async Task Constructor_InvalidPrecision_Throws(int width, int maximumPrecision)
    {
        await Assert.That(() => new ArrowDecimalType(0, 0, width)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ArrowDecimalType(-1, 0, width)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ArrowDecimalType(maximumPrecision + 1, 0, width)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects widths that Arrow decimal does not support.</summary>
    /// <param name="width">The unsupported width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(Width32 - 1)]
    [Arguments(Width128 + 1)]
    public async Task Constructor_UnsupportedWidth_Throws(int width) =>
        await Assert.That(() => new ArrowDecimalType(1, 0, width)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Uses 128-bit storage when no width is specified.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_DefaultWidth_Is128Bits()
    {
        var type = new ArrowDecimalType(Precision128, 0);
        await Assert.That(type.BitWidth).IsEqualTo(Width128);
        await Assert.That(static () => new ArrowDecimalType(Precision128 + 1, 0)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Preserves signed scales independently of precision.</summary>
    /// <param name="scale">The scale to preserve.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(int.MinValue)]
    [Arguments(-Precision256)]
    [Arguments(0)]
    [Arguments(Precision256)]
    [Arguments(int.MaxValue)]
    public async Task Constructor_AnySignedScale_PreservesScale(int scale)
    {
        var type = new ArrowDecimalType(1, scale);
        var value = new ArrowDecimalValue(BigInteger.One, scale);
        await Assert.That(type.Scale).IsEqualTo(scale);
        await Assert.That(value.Scale).IsEqualTo(scale);
    }

    /// <summary>Checks both signs at and immediately inside the precision limit.</summary>
    /// <param name="width">The storage width.</param>
    /// <param name="precision">The precision under test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Width32, Precision32)]
    [Arguments(Width64, Precision64)]
    [Arguments(Width128, Precision128)]
    [Arguments(Width256, Precision256)]
    public async Task Fits_PrecisionBoundary_UsesMagnitude(int width, int precision)
    {
        var type = new ArrowDecimalType(precision, 0, width);
        var limit = BigInteger.Pow(DecimalRadix, precision);
        var inside = limit - BigInteger.One;
        await Assert.That(type.Fits(BigInteger.Zero)).IsTrue();
        await Assert.That(type.Fits(inside)).IsTrue();
        await Assert.That(type.Fits(-inside)).IsTrue();
        await Assert.That(type.Fits(limit)).IsFalse();
        await Assert.That(type.Fits(-limit)).IsFalse();
    }

    /// <summary>Converts decimal extrema without losing high coefficient bits or sign.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromDecimal_Extrema_PreservesFullCoefficient()
    {
        var maximumCoefficient = BigInteger.Parse("79228162514264337593543950335", System.Globalization.CultureInfo.InvariantCulture);
        var maximum = ArrowDecimalValue.FromDecimal(decimal.MaxValue);
        var minimum = ArrowDecimalValue.FromDecimal(decimal.MinValue);
        await Assert.That(maximum.Coefficient).IsEqualTo(maximumCoefficient);
        await Assert.That(minimum.Coefficient).IsEqualTo(-maximumCoefficient);
        await Assert.That(maximum.Scale).IsEqualTo(0);
        await Assert.That(minimum.Scale).IsEqualTo(0);
    }

    /// <summary>Preserves coefficient sign, fractional scale, and trailing zeros.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromDecimal_FractionalValues_PreservesScale()
    {
        var positive = ArrowDecimalValue.FromDecimal(FractionalValue);
        var negative = ArrowDecimalValue.FromDecimal(-FractionalValue);
        var smallest = ArrowDecimalValue.FromDecimal(SmallestDecimal);
        await Assert.That(positive.Coefficient).IsEqualTo(new(FractionalCoefficient));
        await Assert.That(negative.Coefficient).IsEqualTo(new(-FractionalCoefficient));
        await Assert.That(positive.Scale).IsEqualTo(TrailingZeroScale);
        await Assert.That(negative.Scale).IsEqualTo(TrailingZeroScale);
        await Assert.That(smallest.Coefficient).IsEqualTo(BigInteger.One);
        await Assert.That(smallest.Scale).IsEqualTo(DecimalMaximumScale);
    }

    /// <summary>Preserves the stored scale of zero, including negative zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromDecimal_SignedScaledZero_PreservesScale()
    {
        var zero = ArrowDecimalValue.FromDecimal(decimal.Zero);
        var negativeZero = ArrowDecimalValue.FromDecimal(new(0, 0, 0, true, DecimalMaximumScale));
        await Assert.That(zero.Coefficient).IsEqualTo(BigInteger.Zero);
        await Assert.That(zero.Scale).IsEqualTo(0);
        await Assert.That(negativeZero.Coefficient).IsEqualTo(BigInteger.Zero);
        await Assert.That(negativeZero.Scale).IsEqualTo(DecimalMaximumScale);
    }
}
