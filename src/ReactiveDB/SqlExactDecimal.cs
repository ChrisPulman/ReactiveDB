// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Exact decimal helpers for SQL arithmetic, casts and storage.</summary>
internal static class SqlExactDecimal
{
    /// <summary>Largest supported decimal precision.</summary>
    internal const int MaximumPrecision = 38;

    /// <summary>Largest supported CLR decimal scale.</summary>
    internal const int ClrScale = 28;

    /// <summary>Exclusive coefficient magnitude limit of a 38-digit value.</summary>
    internal static readonly Int128 CoefficientLimit = Int128.Parse("100000000000000000000000000000000000000", CultureInfo.InvariantCulture);

    /// <summary>Decimal radix used for scaling.</summary>
    private const int Radix = 10;

    /// <summary>Bit count of one CLR decimal limb.</summary>
    private const int LimbBits = 32;

    /// <summary>Bit offset of the highest CLR decimal coefficient limb.</summary>
    private const int HighLimbShift = 64;

    /// <summary>Width of the CLR decimal metadata and coefficient buffer.</summary>
    private const int PartCount = 4;

    /// <summary>Multiplier for comparing a remainder with a midpoint.</summary>
    private const int Twice = 2;

    /// <summary>Exponent beyond the length of any supported input token.</summary>
    private const long ExponentLimit = Twice * (long)int.MaxValue;

    /// <summary>Maximum magnitude of a CLR decimal coefficient.</summary>
    private static readonly BigInteger ClrLimit = (BigInteger)decimal.MaxValue;

    /// <summary>Cached powers used by decimal rescaling and arithmetic.</summary>
    private static readonly BigInteger[] Powers = BuildPowers();

    /// <summary>Computes a power of the decimal radix.</summary>
    /// <param name="exponent">Nonnegative exponent.</param>
    /// <returns>Exact scale factor.</returns>
    internal static BigInteger Power(int exponent) =>
        exponent < Powers.Length ? Powers[exponent] : BigInteger.Pow(Radix, exponent);

    /// <summary>Returns a CLR decimal when possible, otherwise retains the exact SQL representation.</summary>
    /// <param name="coefficient">Signed decimal coefficient.</param>
    /// <param name="scale">Number of digits following the decimal point.</param>
    /// <param name="precision">Maximum permitted coefficient digits.</param>
    /// <returns>Boxed decimal or null when the coefficient exceeds precision.</returns>
    internal static object? Box(BigInteger coefficient, int scale, int precision = MaximumPrecision)
    {
        var magnitude = BigInteger.Abs(coefficient);
        if (magnitude >= Power(precision))
        {
            return null;
        }

        if (scale <= ClrScale && magnitude <= ClrLimit)
        {
            var bits = (UInt128)magnitude;
            return new decimal(unchecked((int)bits), unchecked((int)(bits >> LimbBits)), unchecked((int)(bits >> HighLimbShift)), coefficient.Sign < 0, (byte)scale);
        }

        return new ExactDecimal((Int128)coefficient, scale);
    }

    /// <summary>Returns a decimal value or reports a precision overflow.</summary>
    /// <param name="coefficient">Exact signed coefficient.</param>
    /// <param name="scale">Number of fractional positions.</param>
    /// <param name="precision">Maximum number of coefficient digits.</param>
    /// <returns>Boxed fixed-point result.</returns>
    /// <exception cref="OverflowException">The coefficient exceeds the result precision.</exception>
    internal static object CheckedBox(BigInteger coefficient, int scale, int precision = MaximumPrecision) =>
        Box(coefficient, scale, precision) ?? throw new OverflowException(string.Create(CultureInfo.InvariantCulture, $"Decimal result exceeds DECIMAL({precision},{scale})."));

    /// <summary>Decomposes an existing SQL numeric value without rounding decimal digits.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Signed coefficient and decimal scale.</returns>
    internal static (BigInteger Coefficient, int Scale) Parts(object value)
    {
        if (value is ExactDecimal wide)
        {
            return (wide.Coefficient, wide.Scale);
        }

        return value is Int128 or UInt128 or BigInteger ? (SqlBigNumber.Integer(value), 0) : Parts(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
    }

    /// <summary>Decomposes a CLR decimal without rounding.</summary>
    /// <param name="number">Decimal input.</param>
    /// <returns>Signed coefficient and decimal scale.</returns>
    internal static (BigInteger Coefficient, int Scale) Parts(decimal number)
    {
        Span<int> parts = stackalloc int[PartCount];
        _ = decimal.GetBits(number, parts);
        var magnitude = ((BigInteger)unchecked((uint)parts[2]) << HighLimbShift)
            | ((BigInteger)unchecked((uint)parts[1]) << LimbBits)
            | unchecked((uint)parts[0]);
        return (parts[^1] < 0 ? -magnitude : magnitude, number.Scale);
    }

    /// <summary>Returns the exact CLR decimal after dropping trailing fractional zeros, if one exists.</summary>
    /// <param name="coefficient">Signed coefficient below 10^38.</param>
    /// <param name="scale">Scale from 0 through 38.</param>
    /// <returns>The exact decimal, or null when no CLR decimal holds the value.</returns>
    internal static decimal? Narrow(Int128 coefficient, int scale)
    {
        while (scale > 0 && coefficient % Radix == 0 && (scale > ClrScale || Int128.Abs(coefficient) > ClrLimit))
        {
            coefficient /= Radix;
            scale--;
        }

        return Box(coefficient, scale) as decimal?;
    }

    /// <summary>Parses invariant text into an exact value without rounding.</summary>
    /// <param name="text">Decimal text with an optional exponent.</param>
    /// <param name="value">Parsed value, or zero on failure.</param>
    /// <returns>Whether the text holds a value within 38 digits and scale 38.</returns>
    internal static bool TryCreate(ReadOnlySpan<char> text, out ExactDecimal value)
    {
        value = default;
        if (!TryParse(text, out var coefficient, out var scale) || scale > MaximumPrecision || (scale < -MaximumPrecision && !coefficient.IsZero))
        {
            return false;
        }

        var scaled = Rescale(coefficient, scale, (int)Math.Max(scale, 0));
        if (BigInteger.Abs(scaled) >= Power(MaximumPrecision))
        {
            return false;
        }

        value = new((Int128)scaled, (int)Math.Max(scale, 0));
        return true;
    }

    /// <summary>Counts decimal digits of a coefficient without allocating.</summary>
    /// <param name="coefficient">Signed coefficient below 10^38.</param>
    /// <returns>Number of digits, including one for zero.</returns>
    internal static int CountDigits(Int128 coefficient)
    {
        var magnitude = Int128.Abs(coefficient);
        var digits = 1;
        while (magnitude >= Radix)
        {
            magnitude /= Radix;
            digits++;
        }

        return digits;
    }

    /// <summary>Parses invariant decimal text without losing digits before rounding.</summary>
    /// <param name="input">Decimal text with an optional exponent.</param>
    /// <param name="coefficient">Parsed signed coefficient.</param>
    /// <param name="scale">Scale adjusted by the exponent.</param>
    /// <returns>Whether the entire input matched the decimal grammar.</returns>
    internal static bool TryParse(ReadOnlySpan<char> input, out BigInteger coefficient, out long scale)
    {
        coefficient = default;
        scale = 0;
        var text = input.Trim();
        if (text.IsEmpty)
        {
            return false;
        }

        var negative = text[0] == '-';
        if (text[0] is '+' or '-')
        {
            text = text[1..];
        }

        var end = text.IndexOfAny('e', 'E');
        if (end >= 0 && !TryReadExponent(text[(end + 1)..], out scale))
        {
            return false;
        }

        if (!TryReadSignificand(end < 0 ? text : text[..end], out coefficient, out var fractionDigits))
        {
            return false;
        }

        coefficient = negative ? -coefficient : coefficient;
        scale += fractionDigits;
        return true;
    }

    /// <summary>Converts an input to a fixed-point value after a single rounding step.</summary>
    /// <param name="value">Scalar input or a validated storage cell.</param>
    /// <param name="precision">Target precision.</param>
    /// <param name="scale">Target fractional scale.</param>
    /// <returns>Converted value or null when the conversion fails.</returns>
    internal static object? Cast(object value, int precision, int scale)
    {
        if (value is Stored stored)
        {
            return ReadStored(stored.Value, precision, scale);
        }

        if (value is string text)
        {
            return CastText(text, precision, scale);
        }

        if (value is double or float)
        {
            return CastFloating(value, precision, scale);
        }

        if (value is bool || SqlComparison.IsNumber(value))
        {
            var (coefficient, sourceScale) = Parts(value);
            return Box(Rescale(coefficient, sourceScale, scale), scale, precision);
        }

        return null;
    }

    /// <summary>Aligns or rounds a coefficient to the requested decimal scale.</summary>
    /// <param name="coefficient">Signed source coefficient.</param>
    /// <param name="from">Original scale.</param>
    /// <param name="to">Requested scale.</param>
    /// <param name="mode">Rule for rounding discarded digits.</param>
    /// <returns>Coefficient at the requested scale.</returns>
    internal static BigInteger Rescale(BigInteger coefficient, long from, int to, MidpointRounding mode = MidpointRounding.AwayFromZero)
    {
        if (coefficient.IsZero || from == to)
        {
            return coefficient;
        }

        if (from < to)
        {
            return coefficient * Power(checked((int)(to - from)));
        }

        var shift = from - to;
        return shift >= Powers.Length && shift > Digits(coefficient) ? BigInteger.Zero : Divide(coefficient, Power((int)shift), mode);
    }

    /// <summary>Divides exact integers with a single rounding decision.</summary>
    /// <param name="numerator">Signed dividend.</param>
    /// <param name="denominator">Nonzero divisor.</param>
    /// <param name="mode">Rule for rounding the remainder.</param>
    /// <returns>Rounded signed quotient.</returns>
    internal static BigInteger Divide(BigInteger numerator, BigInteger denominator, MidpointRounding mode)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        var midpoint = (BigInteger.Abs(remainder) * Twice).CompareTo(BigInteger.Abs(denominator));
        return mode != MidpointRounding.ToZero && (midpoint > 0 || (midpoint == 0 && (mode == MidpointRounding.AwayFromZero || !quotient.IsEven)))
            ? quotient + (numerator.Sign * denominator.Sign)
            : quotient;
    }

    /// <summary>Reads the exponent as a signed scale adjustment without allocating giant powers.</summary>
    /// <param name="text">Signed exponent text.</param>
    /// <param name="scale">Scale adjustment, bounded beyond the maximum input length.</param>
    /// <returns>Whether the entire exponent was valid.</returns>
    private static bool TryReadExponent(ReadOnlySpan<char> text, out long scale)
    {
        scale = 0;
        if (text.IsEmpty)
        {
            return false;
        }

        var negative = text[0] == '-';
        var digits = text[0] is '+' or '-' ? text[1..] : text;
        if (digits.IsEmpty || digits.ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        foreach (var digit in digits)
        {
            scale = Math.Min((scale * Radix) + (digit - '0'), ExponentLimit);
        }

        scale = negative ? scale : -scale;
        return true;
    }

    /// <summary>Reads the complete unsigned significand and counts its fractional digits.</summary>
    /// <param name="text">Digits with an optional decimal point.</param>
    /// <param name="coefficient">Parsed coefficient magnitude.</param>
    /// <param name="fractionDigits">Number of digits following the decimal point.</param>
    /// <returns>Whether the significand was valid.</returns>
    private static bool TryReadSignificand(ReadOnlySpan<char> text, out BigInteger coefficient, out int fractionDigits)
    {
        var dot = text.IndexOf('.');
        var whole = dot < 0 ? text : text[..dot];
        var fraction = dot < 0 ? ReadOnlySpan<char>.Empty : text[(dot + 1)..];
        coefficient = default;
        fractionDigits = fraction.Length;
        if ((whole.IsEmpty && fraction.IsEmpty) || whole.ContainsAnyExceptInRange('0', '9') || fraction.ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        var digits = dot < 0 ? whole.ToString() : string.Concat(whole, fraction);
        coefficient = BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Verifies that a persisted cell fits its declared dimensions without rounding.</summary>
    /// <param name="value">Exact decimal from storage.</param>
    /// <param name="precision">Declared precision.</param>
    /// <param name="scale">Declared scale.</param>
    /// <returns>Validated exact decimal cell.</returns>
    /// <exception cref="InvalidDataException">The cell does not match its declaration.</exception>
    private static ExactDecimal ReadStored(ExactDecimal value, int precision, int scale) =>
        scale == value.Scale && BigInteger.Abs(value.Coefficient) < Power(precision)
            ? value
            : throw new InvalidDataException("Stored decimal does not match its declared precision and scale.");

    /// <summary>Parses invariant text and rounds without allowing extreme powers to allocate.</summary>
    /// <param name="text">Input decimal text.</param>
    /// <param name="precision">Target precision.</param>
    /// <param name="scale">Target fractional scale.</param>
    /// <returns>Converted value or null when the conversion fails.</returns>
    private static object? CastText(string text, int precision, int scale) =>
        TryParse(text, out var coefficient, out var sourceScale) && (coefficient.IsZero || scale - sourceScale <= precision)
            ? Box(Rescale(coefficient, sourceScale, scale), scale, precision)
            : null;

    /// <summary>Rounds the SQL number once, using the binary value for results beyond CLR decimal.</summary>
    /// <param name="value">Single or double precision input.</param>
    /// <param name="precision">Target precision.</param>
    /// <param name="scale">Target fractional scale.</param>
    /// <returns>Converted value or null when the conversion fails.</returns>
    private static object? CastFloating(object value, int precision, int scale)
    {
        var real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if (!double.IsFinite(real))
        {
            return null;
        }

        if (scale <= ClrScale && real > (double)decimal.MinValue && real < (double)decimal.MaxValue)
        {
            // Going through decimal first can create a false midpoint at a smaller scale.
            var number = value is double ? SqlRealNumber.Parts(real) : Parts(SqlWideMath.ToDecimal(value));
            var converted = Box(Rescale(number.Coefficient, number.Scale, scale), scale, precision);
            if (precision <= ClrScale || converted is decimal)
            {
                return converted;
            }
        }

        return Box(RoundFloating(real, scale), scale, precision);
    }

    /// <summary>Rounds a binary floating value outside CLR decimal's conversion domain.</summary>
    /// <param name="value">Finite, nonzero floating value.</param>
    /// <param name="scale">Decimal result scale.</param>
    /// <returns>Rounded signed decimal coefficient.</returns>
    private static BigInteger RoundFloating(double value, int scale)
    {
        const int significandBits = 52;
        const int exponentBias = 1023;
        const int exponentMask = 2047;
        const ulong implicitBit = 1UL << significandBits;
        var bits = BitConverter.DoubleToUInt64Bits(value);
        var exponent = (int)(bits >> significandBits) & exponentMask;
        var significand = (bits & (implicitBit - 1)) | (exponent == 0 ? 0 : implicitBit);
        var shift = Math.Max(1, exponent) - exponentBias - significandBits;
        var signed = value < 0 ? -(BigInteger)significand : significand;
        var coefficient = signed * Power(scale);
        return shift >= 0 ? coefficient << shift : Divide(coefficient, BigInteger.One << -shift, MidpointRounding.AwayFromZero);
    }

    /// <summary>Counts decimal digits without counting the sign.</summary>
    /// <param name="integer">Coefficient magnitude or signed integer.</param>
    /// <returns>Number of digits, including one for zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Digits(BigInteger integer) => BigInteger.Abs(integer).ToString(CultureInfo.InvariantCulture).Length;

    /// <summary>Precomputes bounded powers through the largest multiplication scale.</summary>
    /// <returns>Scale factors indexed by exponent.</returns>
    private static BigInteger[] BuildPowers()
    {
        var powers = new BigInteger[(Twice * MaximumPrecision) + 1];
        powers[0] = BigInteger.One;
        for (var index = 1; index < powers.Length; index++)
        {
            powers[index] = powers[index - 1] * Radix;
        }

        return powers;
    }

    /// <summary>Marks a decoded coefficient for validation against its stored declaration.</summary>
    /// <param name="Value">Exact decimal contained in a versioned cell.</param>
    internal readonly record struct Stored(ExactDecimal Value);
}
