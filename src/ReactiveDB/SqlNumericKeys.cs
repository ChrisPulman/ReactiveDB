// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Numeric ordering and cross-width key hashing.</summary>
internal static class SqlNumericKeys
{
    /// <summary>Recognizes nonzero floating values below the minimum CLR decimal quantum.</summary>
    /// <param name="value">Floating operand.</param>
    /// <returns>Whether decimal normalization would discard significant magnitude.</returns>
    internal static bool Tiny(double value)
    {
        const double quantum = 1e-28;
        return Math.Abs(value) is > 0 and < quantum;
    }

    /// <summary>Checks whether either operand needs comparison below the decimal quantum.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Whether to compare in binary64.</returns>
    internal static bool EitherTiny(double left, double right) => Tiny(left) || Tiny(right);

    /// <summary>Orders NaN above infinities and compares finite numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Relative order.</returns>
    internal static int Compare(object left, object right)
    {
        if (left is UInt128 first && right is UInt128 second)
        {
            return first.CompareTo(second);
        }

        if (left is BigInteger or UInt128)
        {
            return CompareInteger(SqlBigNumber.Integer(left), right);
        }

        return right is BigInteger or UInt128 ? -CompareInteger(SqlBigNumber.Integer(right), left) : CompareFixed(left, right);
    }

    /// <summary>Hashes numeric values through their shared equality domain.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Hash.</returns>
    internal static int Hash(object value)
    {
        if (value is BigInteger or UInt128)
        {
            return ExtendedHash(SqlBigNumber.Integer(value));
        }

        if (value is ExactDecimal exact)
        {
            var (coefficient, scale) = NormalizeExact(exact);
            return scale == 0 ? WideHash(coefficient) : HashFraction(coefficient, scale);
        }

        if (value is Int128 wide)
        {
            return WideHash(wide);
        }

        return value is float or double ? FloatingHash(value) : Convert.ToDecimal(value, CultureInfo.InvariantCulture).GetHashCode();
    }

    /// <summary>Preserves both halves of integers when estimating distinct keys.</summary>
    /// <param name="value">SQL number.</param>
    /// <returns>A full-width key independent of the integer storage type.</returns>
    internal static ulong Fingerprint(object value)
    {
        if (value is BigInteger or UInt128)
        {
            var integer = SqlBigNumber.Integer(value);
            return integer >= Int128.MinValue && integer <= Int128.MaxValue ? Fold((Int128)integer) : unchecked((uint)ExtendedHash(integer));
        }

        return FixedFingerprint(value);
    }

    /// <summary>Combines both halves without losing correlated high and low bits.</summary>
    /// <param name="value">Integral key.</param>
    /// <returns>Combined word.</returns>
    internal static ulong Fold(Int128 value)
    {
        const int half = 64;
        return unchecked((ulong)value ^ SqlSampleRandom.Mix((ulong)(value >> half)));
    }

    /// <summary>Hashes a fractional decimal after stripping insignificant zeros.</summary>
    /// <param name="coefficient">Normalized coefficient.</param>
    /// <param name="scale">Normalized fractional scale.</param>
    /// <returns>Hash compatible with equal CLR decimals.</returns>
    private static int HashFraction(Int128 coefficient, int scale) =>
        SqlExactDecimal.Box(coefficient, scale) is decimal small ? small.GetHashCode() : HashCode.Combine(coefficient, scale);

    /// <summary>Fingerprints a decimal without discarding its high coefficient bits.</summary>
    /// <param name="value">Exact decimal key.</param>
    /// <returns>Fingerprint independent of equivalent value representation.</returns>
    private static ulong ExactFingerprint(ExactDecimal value)
    {
        var (coefficient, scale) = NormalizeExact(value);
        if (scale == 0)
        {
            return Fold(coefficient);
        }

        return SqlExactDecimal.Box(coefficient, scale) is decimal small
            ? Fingerprint(small)
            : Fold(coefficient) ^ SqlSampleRandom.Mix((ulong)scale);
    }

    /// <summary>Compares a wide decimal with a numeric operand without narrowing its coefficient.</summary>
    /// <param name="left">Exact decimal.</param>
    /// <param name="right">Other numeric value.</param>
    /// <returns>Relative numeric order.</returns>
    private static int CompareExact(ExactDecimal left, object right)
    {
        if (right is float or double)
        {
            var real = SqlWideMath.ToDouble(right);
            if (Tiny(real))
            {
                return CompareTiny(left.Coefficient, left.Scale, real);
            }

            if (!double.IsFinite(real))
            {
                return double.IsNegativeInfinity(real) ? 1 : -1;
            }

            if (OutsideDecimal(real))
            {
                return ((BigInteger)left.Coefficient).CompareTo(new BigInteger(real) * SqlExactDecimal.Power(left.Scale));
            }
        }

        var (coefficient, scale) = SqlExactDecimal.Parts(right);
        var common = Math.Max(left.Scale, scale);
        return SqlExactDecimal.Rescale(left.Coefficient, left.Scale, common).CompareTo(SqlExactDecimal.Rescale(coefficient, scale, common));
    }

    /// <summary>Removes insignificant zeros so equivalent key encodings hash identically.</summary>
    /// <param name="value">Exact decimal key.</param>
    /// <returns>Normalized coefficient and scale.</returns>
    private static (Int128 Coefficient, int Scale) NormalizeExact(ExactDecimal value)
    {
        var coefficient = value.Coefficient;
        var scale = value.Scale;
        const int radix = 10;
        while (scale != 0 && coefficient % radix == 0)
        {
            coefficient /= radix;
            scale--;
        }

        return (coefficient, scale);
    }

    /// <summary>Hashes finite and nonfinite floating operands.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Normalized hash.</returns>
    private static int FloatingHash(object value)
    {
        var number = SqlWideMath.ToDouble(value);
        if (Tiny(number))
        {
            return number.GetHashCode();
        }

        if (OutsideDecimal(number) || double.IsNaN(number))
        {
            return number >= (double)Int128.MinValue && number < (double)Int128.MaxValue
                ? WideHash((Int128)number)
                : number.GetHashCode();
        }

        return Convert.ToDecimal(value, CultureInfo.InvariantCulture).GetHashCode();
    }

    /// <summary>Hashes wide integers compatibly with ordinary decimal keys.</summary>
    /// <param name="value">Integer.</param>
    /// <returns>Hash.</returns>
    private static int WideHash(Int128 value) =>
        value >= (Int128)decimal.MinValue && value <= (Int128)decimal.MaxValue ? ((decimal)value).GetHashCode() : value.GetHashCode();

    /// <summary>Compares operands including at least one floating value.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative order.</returns>
    private static int Floating(object left, object right)
    {
        var a = SqlWideMath.ToDouble(left);
        var b = SqlWideMath.ToDouble(right);
        if (double.IsNaN(a) || double.IsNaN(b))
        {
            return double.IsNaN(a).CompareTo(double.IsNaN(b));
        }

        if (EitherTiny(a, b))
        {
            return a.CompareTo(b);
        }

        if (FloatingOutside(left, a) || FloatingOutside(right, b))
        {
            if (left is Int128 wide)
            {
                return -FloatingWide(b, wide);
            }

            return right is Int128 other ? FloatingWide(a, other) : CompareExtreme(left, right, a, b);
        }

        return left is Int128 || right is Int128
            ? SqlWideMath.Compare(Normalize(left), Normalize(right))
            : Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
    }

    /// <summary>Distinguishes decimal boundary values from rounded floating endpoints.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="a">First promoted value.</param>
    /// <param name="b">Second promoted value.</param>
    /// <returns>Relative order.</returns>
    private static int CompareExtreme(object left, object right, double a, double b)
    {
        var order = a.CompareTo(b);
        if (order != 0)
        {
            return order;
        }

        if (left is decimal)
        {
            return -Math.Sign(b);
        }

        return right is decimal ? Math.Sign(a) : 0;
    }

    /// <summary>Compares a large floating value against an exact wide integer.</summary>
    /// <param name="number">Floating operand.</param>
    /// <param name="integer">Wide operand.</param>
    /// <returns>Relative order.</returns>
    private static int FloatingWide(double number, Int128 integer)
    {
        if (number >= (double)Int128.MaxValue)
        {
            return 1;
        }

        return number < (double)Int128.MinValue ? -1 : ((Int128)number).CompareTo(integer);
    }

    /// <summary>Normalizes ordinary floating precision before wide comparison.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Decimal or existing integer.</returns>
    private static object Normalize(object value) => value is float or double ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : value;

    /// <summary>Detects floating values requiring a wider comparison domain.</summary>
    /// <param name="value">Original number.</param>
    /// <param name="promoted">Promoted value.</param>
    /// <returns>Whether floating and outside decimal range.</returns>
    private static bool FloatingOutside(object value, double promoted) => value is float or double && OutsideDecimal(promoted);

    /// <summary>Checks the range in which decimal conversion is unavailable.</summary>
    /// <param name="value">Promoted value.</param>
    /// <returns>Whether outside decimal bounds.</returns>
    private static bool OutsideDecimal(double value) => value <= (double)decimal.MinValue || value >= (double)decimal.MaxValue;

    /// <summary>Compares an integer to another numeric domain without rounding either integer.</summary>
    /// <param name="integer">Unbounded integer key.</param>
    /// <param name="other">Other numeric operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareInteger(BigInteger integer, object other)
    {
        if (other is float or double)
        {
            var real = SqlWideMath.ToDouble(other);
            if (Tiny(real))
            {
                return CompareTiny(integer, 0, real);
            }

            if (!double.IsFinite(real))
            {
                return double.IsNegativeInfinity(real) ? 1 : -1;
            }

            if (OutsideDecimal(real))
            {
                return integer.CompareTo(new BigInteger(real));
            }
        }

        var (coefficient, scale) = SqlExactDecimal.Parts(other);
        return (integer * SqlExactDecimal.Power(scale)).CompareTo(coefficient);
    }

    /// <summary>Uses the same hash as equal fixed-width and floating-point keys.</summary>
    /// <param name="integer">Exact integer.</param>
    /// <returns>Normalized hash.</returns>
    private static int ExtendedHash(BigInteger integer)
    {
        if (integer >= Int128.MinValue && integer <= Int128.MaxValue)
        {
            return WideHash((Int128)integer);
        }

        var real = (double)integer;
        return double.IsFinite(real) && new BigInteger(real) == integer ? real.GetHashCode() : integer.GetHashCode();
    }

    /// <summary>Orders fixed-width numbers.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareFixed(object left, object right)
    {
        if (left is ExactDecimal exactLeft)
        {
            return CompareExact(exactLeft, right);
        }

        if (right is ExactDecimal exactRight)
        {
            return -CompareExact(exactRight, left);
        }

        if (left is not (float or double) && right is not (float or double))
        {
            return left is Int128 || right is Int128
                ? SqlWideMath.Compare(left, right)
                : Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
        }

        return Floating(left, right);
    }

    /// <summary>Generates a stable representation of a fixed-width key.</summary>
    /// <param name="value">Numeric key.</param>
    /// <returns>Fingerprint.</returns>
    private static ulong FixedFingerprint(object value)
    {
        if (value is ExactDecimal exactValue)
        {
            return ExactFingerprint(exactValue);
        }

        if (value is Int128 wide)
        {
            return Fold(wide);
        }

        if (value is float or double)
        {
            var real = SqlWideMath.ToDouble(value);
            if (Tiny(real))
            {
                return BitConverter.DoubleToUInt64Bits(real);
            }

            if (OutsideDecimal(real) || double.IsNaN(real))
            {
                return real >= (double)Int128.MinValue && real < (double)Int128.MaxValue
                    ? Fold((Int128)real)
                    : unchecked((uint)real.GetHashCode());
            }
        }

        return DecimalFingerprint(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
    }

    /// <summary>Generates a fingerprint in the ordinary decimal domain.</summary>
    /// <param name="exact">Normalized value.</param>
    /// <returns>Fingerprint.</returns>
    private static ulong DecimalFingerprint(decimal exact) =>
        decimal.IsInteger(exact) ? Fold((Int128)exact) : BitConverter.DoubleToUInt64Bits((double)exact) ^ unchecked((uint)exact.GetHashCode());

    /// <summary>Compares an exact decimal coefficient to a tiny binary floating value without underflow.</summary>
    /// <param name="coefficient">Signed exact coefficient.</param>
    /// <param name="scale">Exact decimal scale.</param>
    /// <param name="value">Nonzero tiny floating value.</param>
    /// <returns>Exact relative order.</returns>
    private static int CompareTiny(BigInteger coefficient, int scale, double value)
    {
        const int radix = 10;
        var (mantissa, exponent) = SqlFloatingTail.Components(value);
        return (coefficient << -exponent).CompareTo(mantissa * BigInteger.Pow(radix, scale));
    }
}
