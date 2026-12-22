// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Rounds an exact integer ratio once to an IEEE binary64 value.</summary>
internal static class SqlIntegerRatio
{
    /// <summary>Number of explicit binary64 significand bits.</summary>
    private const int FractionBits = 52;

    /// <summary>Largest normal binary exponent.</summary>
    private const int MaximumExponent = 1023;

    /// <summary>Smallest normal binary exponent.</summary>
    private const int MinimumNormalExponent = -1022;

    /// <summary>Exponent of the smallest positive binary64 value.</summary>
    private const int MinimumExponent = -1074;

    /// <summary>Largest integer for which every lower integer converts exactly.</summary>
    private const long ExactIntegerLimit = 1L << (FractionBits + 1);

    /// <summary>Rounds wide integers consistently with the unsigned 128-bit SQL carrier.</summary>
    /// <param name="value">Integer to round.</param>
    /// <returns>Nearest binary64 value, including infinity on overflow.</returns>
    internal static double ToDouble(BigInteger value)
    {
        const int carrierBits = 128;
        var magnitude = BigInteger.Abs(value);
        return magnitude.GetBitLength() <= carrierBits
            ? Signed((double)(UInt128)magnitude, value.Sign < 0)
            : Divide(value, BigInteger.One);
    }

    /// <summary>Divides exact integers with ties-to-even rounding and IEEE zero-divisor behavior.</summary>
    /// <param name="numerator">Signed dividend.</param>
    /// <param name="denominator">Signed divisor.</param>
    /// <returns>Nearest binary64 ratio, including signed zero and infinities.</returns>
    internal static double Divide(BigInteger numerator, BigInteger denominator)
    {
        var negative = (numerator.Sign < 0) != (denominator.Sign < 0);
        var a = BigInteger.Abs(numerator);
        var b = BigInteger.Abs(denominator);
        if (a <= ExactIntegerLimit && b <= ExactIntegerLimit)
        {
            return (double)numerator / (double)denominator;
        }

        if (b.IsZero)
        {
            return Signed(double.PositiveInfinity, negative);
        }

        if (a.IsZero)
        {
            return Signed(0D, negative);
        }

        var exponent = a.GetBitLength() - b.GetBitLength();
        if (exponent > MaximumExponent + 1)
        {
            return Signed(double.PositiveInfinity, negative);
        }

        if (exponent < MinimumExponent - 1)
        {
            return Signed(0D, negative);
        }

        var result = Magnitude(a, b, (int)exponent);
        return Signed(result, negative);
    }

    /// <summary>Applies the ratio sign, including to zero.</summary>
    /// <param name="value">Nonnegative magnitude.</param>
    /// <param name="negative">Whether to negate it.</param>
    /// <returns>Signed result.</returns>
    private static double Signed(double value, bool negative) => negative ? -value : value;

    /// <summary>Rounds the magnitude after excluding distant overflow and underflow.</summary>
    /// <param name="a">Positive numerator.</param>
    /// <param name="b">Positive denominator.</param>
    /// <param name="power">Difference in operand bit lengths.</param>
    /// <returns>Rounded nonnegative binary64 magnitude.</returns>
    private static double Magnitude(BigInteger a, BigInteger b, int power)
    {
        if ((power >= 0 ? a.CompareTo(b << power) : (a << -power).CompareTo(b)) < 0)
        {
            power--;
        }

        var shift = power < MinimumNormalExponent ? -MinimumExponent : FractionBits - power;
        var scaledNumerator = shift >= 0 ? a << shift : a;
        var scaledDenominator = shift >= 0 ? b : b << -shift;
        var significand = BigInteger.DivRem(scaledNumerator, scaledDenominator, out var remainder);
        var halfway = (remainder << 1).CompareTo(scaledDenominator);
        if (halfway > 0 || (halfway == 0 && !significand.IsEven))
        {
            significand++;
        }

        return Math.ScaleB((double)significand, -shift);
    }
}
