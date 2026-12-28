// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Numeric ordering and cross-width key hashing.</summary>
internal static class SqlNumericKeys
{
    /// <summary>Orders NaN above infinities and compares finite numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Relative order.</returns>
    internal static int Compare(object left, object right)
    {
        if (left is float or double || right is float or double)
        {
            return CompareFloating(left, right);
        }

        return SqlBigNumber.IsExtended(left) || SqlBigNumber.IsExtended(right) ? CompareExtended(left, right) : CompareFixed(left, right);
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

        return value is float or double ? SqlRealNumber.Hash(SqlWideMath.ToDouble(value)) : Convert.ToDecimal(value, CultureInfo.InvariantCulture).GetHashCode();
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

    /// <summary>Compares operands that include at least one floating value.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareFloating(object left, object right)
    {
        if (left is not (float or double))
        {
            return -SqlRealNumber.Compare(SqlWideMath.ToDouble(right), left);
        }

        var real = SqlWideMath.ToDouble(left);
        return right is float or double ? DoubleVectorKernel.Order(real, SqlWideMath.ToDouble(right)) : SqlRealNumber.Compare(real, right);
    }

    /// <summary>Compares exact operands that include at least one extended integer.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareExtended(object left, object right)
    {
        if (left is UInt128 first && right is UInt128 second)
        {
            return first.CompareTo(second);
        }

        return SqlBigNumber.IsExtended(left)
            ? CompareInteger(SqlBigNumber.Integer(left), right)
            : -CompareInteger(SqlBigNumber.Integer(right), left);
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

    /// <summary>Compares a wide decimal with an exact operand without narrowing its coefficient.</summary>
    /// <param name="left">Exact decimal.</param>
    /// <param name="right">Other exact value.</param>
    /// <returns>Relative numeric order.</returns>
    private static int CompareExact(ExactDecimal left, object right)
    {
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

    /// <summary>Hashes wide integers compatibly with ordinary decimal keys.</summary>
    /// <param name="value">Integer.</param>
    /// <returns>Hash.</returns>
    private static int WideHash(Int128 value) =>
        value >= (Int128)decimal.MinValue && value <= (Int128)decimal.MaxValue ? ((decimal)value).GetHashCode() : value.GetHashCode();

    /// <summary>Compares an integer to another exact domain without rounding either operand.</summary>
    /// <param name="integer">Unbounded integer key.</param>
    /// <param name="other">Other exact operand.</param>
    /// <returns>Relative order.</returns>
    private static int CompareInteger(BigInteger integer, object other)
    {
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

    /// <summary>Orders exact fixed-width numbers.</summary>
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

        return left is Int128 || right is Int128
            ? SqlWideMath.Compare(left, right)
            : Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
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

        return value is float or double
            ? FloatingFingerprint(SqlWideMath.ToDouble(value))
            : DecimalFingerprint(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
    }

    /// <summary>Generates a fingerprint in the ordinary decimal domain.</summary>
    /// <param name="exact">Normalized value.</param>
    /// <returns>Fingerprint.</returns>
    private static ulong DecimalFingerprint(decimal exact) =>
        decimal.IsInteger(exact) ? Fold((Int128)exact) : BitConverter.DoubleToUInt64Bits(SqlRealNumber.FromDecimal(exact)) ^ unchecked((uint)exact.GetHashCode());

    /// <summary>Generates the fingerprint of the exact number of a floating value.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Fingerprint shared with an equal integer or decimal.</returns>
    private static ulong FloatingFingerprint(double value)
    {
        if (double.IsInteger(value))
        {
            return value >= (double)Int128.MinValue && value < (double)Int128.MaxValue ? Fold((Int128)value) : unchecked((uint)value.GetHashCode());
        }

        if (!double.IsFinite(value))
        {
            // The runtime hash of NaN and both infinities is the same.
            return BitConverter.DoubleToUInt64Bits(double.IsNaN(value) ? double.NaN : value);
        }

        var (coefficient, scale) = SqlRealNumber.Parts(value);
        return scale <= SqlExactDecimal.MaximumPrecision
            ? ExactFingerprint(new((Int128)coefficient, scale))
            : BitConverter.DoubleToUInt64Bits(value);
    }
}
