// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Gives each finite binary floating value one exact number that does not depend on the target runtime.</summary>
/// <remarks>
/// An integral value is that integer. Any other value is the shortest decimal that reads back as the same double.
/// The mapping is strictly increasing, so doubles order by their binary value and never share a number.
/// </remarks>
internal static class SqlRealNumber
{
    /// <summary>First integral magnitude at which adjacent doubles skip integers.</summary>
    private const long ExactIntegers = 1L << (FractionBits + 1);

    /// <summary>Stored significand bits.</summary>
    private const int FractionBits = 52;

    /// <summary>Exponent of the least significant bit when the stored exponent is zero.</summary>
    private const int ExponentBias = 1075;

    /// <summary>Quarter units in one decimal digit.</summary>
    private const int Quarters = 4;

    /// <summary>Quarter units in one half of a decimal digit.</summary>
    private const int Half = 2;

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>First magnitude above the 64-bit signed range.</summary>
    private const double LongLimit = 9_223_372_036_854_775_808D;

    /// <summary>First magnitude above the CLR decimal range.</summary>
    private const double DecimalLimit = LongLimit * (1L << 33);

    /// <summary>First magnitude above the 128-bit signed range.</summary>
    private const double WideLimit = LongLimit * LongLimit * Half;

    /// <summary>Bits in one half of a wide power.</summary>
    private const int HalfBits = 64;

    /// <summary>Bits in the coefficient of a CLR decimal.</summary>
    private const int DecimalBits = 96;

    /// <summary>Powers of ten that a signed 64-bit integer holds.</summary>
    private static readonly long[] Factors = BuildFactors();

    /// <summary>Powers of five below 25 bits.</summary>
    private static readonly uint[] Fives = [1, 5, 25, 125, 625, 3_125, 15_625, 78_125, 390_625, 1_953_125, 9_765_625];

    /// <summary>Normalized powers of ten for every fractional binary64 exponent.</summary>
    private static readonly (ulong High, ulong Low)[] Powers = BuildPowers();

    /// <summary>Writes invariant round-trip text using the same fractional digits as numeric comparisons.</summary>
    /// <param name="value">Floating operand.</param>
    /// <returns>General format, with a signed exponent below 0.0001.</returns>
    internal static string Text(double value)
    {
        if (double.IsInteger(value) || !double.IsFinite(value))
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        const double fixedMinimum = 0.0001;
        var magnitude = Math.Abs(value);
        var (digits, scale) = Shortest(magnitude);
        if (magnitude >= fixedMinimum)
        {
            return Fraction(digits, scale, value < 0).ToString(CultureInfo.InvariantCulture);
        }

        // Reserve one position before the digits to insert the point without moving the tail.
        const int capacity = 24;
        Span<char> buffer = stackalloc char[capacity];
        var start = value < 0 ? 1 : 0;
        buffer[0] = '-';
        _ = digits.TryFormat(buffer[(start + 1)..], out var length, provider: CultureInfo.InvariantCulture);
        buffer[start] = buffer[start + 1];
        buffer[start + 1] = '.';
        var end = start + length + (length > 1 ? 1 : 0);
        const string prefix = "E-";
        prefix.CopyTo(buffer[end..]);
        end += prefix.Length;
        _ = (scale - length + 1).TryFormat(buffer[end..], out var written, "D2", CultureInfo.InvariantCulture);
        return new(buffer[..(end + written)]);
    }

    /// <summary>Finds the exact number of a finite value.</summary>
    /// <param name="value">Finite value.</param>
    /// <returns>Signed coefficient and nonnegative fractional scale without insignificant zeros.</returns>
    internal static (BigInteger Coefficient, int Scale) Parts(double value)
    {
        if (double.IsInteger(value))
        {
            return (new(value), 0);
        }

        var (digits, scale) = Shortest(Math.Abs(value));
        return (value < 0 ? -(BigInteger)digits : digits, scale);
    }

    /// <summary>Converts a value in the CLR decimal range, rounding only digits beyond its fractional scale.</summary>
    /// <param name="value">Finite value whose magnitude is below the first unrepresentable integer.</param>
    /// <returns>Exact number, or the nearest one with 28 fractional digits.</returns>
    /// <exception cref="OverflowException">The value is NaN or infinite.</exception>
    internal static decimal ToDecimal(double value)
    {
        if (double.IsInteger(value))
        {
            return Whole(value);
        }

        if (!double.IsFinite(value))
        {
            throw new OverflowException("NaN and infinities have no decimal value.");
        }

        var (digits, scale) = Shortest(Math.Abs(value));
        if (scale <= SqlExactDecimal.ClrScale)
        {
            return Fraction(digits, scale, value < 0);
        }

        var rounded = SqlExactDecimal.Rescale(digits, scale, SqlExactDecimal.ClrScale, MidpointRounding.ToEven);
        return Fraction((ulong)rounded, SqlExactDecimal.ClrScale, value < 0);
    }

    /// <summary>Converts a fixed-point number to the nearest double, with ties to even.</summary>
    /// <param name="value">Exact number.</param>
    /// <returns>Same double on every target.</returns>
    internal static double FromDecimal(decimal value)
    {
        const int parts = 4;
        const int exactPowers = 22;
        Span<int> bits = stackalloc int[parts];
        _ = decimal.GetBits(value, bits);
        var low = ((ulong)unchecked((uint)bits[1]) << (HalfBits / Half)) | unchecked((uint)bits[0]);
        if (bits[Half] == 0 && low <= ExactIntegers && value.Scale <= exactPowers)
        {
            // Both operands of the conversion are exact doubles, so its only rounding is the division.
            return (double)value;
        }

        // The .NET 10 conversion rounds the coefficient before it divides.
        const int capacity = 32;
        Span<char> text = stackalloc char[capacity];
        _ = value.TryFormat(text, out var length, default, CultureInfo.InvariantCulture);
        return double.Parse(text[..length], CultureInfo.InvariantCulture);
    }

    /// <summary>Converts scaled integers that <see cref="TryAdd"/> accumulated.</summary>
    /// <param name="units">Coefficient in the CLR decimal range.</param>
    /// <param name="scale">Fractional scale.</param>
    /// <returns>Exact number.</returns>
    internal static decimal FromUnits(Int128 units, int scale)
    {
        const int word = 32;
        var magnitude = (UInt128)Int128.Abs(units);
        return new(
            unchecked((int)(uint)magnitude),
            unchecked((int)(uint)(magnitude >> word)),
            unchecked((int)(uint)(magnitude >> HalfBits)),
            Int128.IsNegative(units),
            (byte)scale);
    }

    /// <summary>Adds the exact number of a value to a scaled integer while a CLR decimal could hold every digit.</summary>
    /// <param name="value">Finite or nonfinite input.</param>
    /// <param name="units">Coefficient in the CLR decimal range.</param>
    /// <param name="scale">Fractional scale, which only grows.</param>
    /// <returns>Whether the value was added. Otherwise nothing changed.</returns>
    internal static bool TryAdd(double value, ref Int128 units, ref int scale)
    {
        if (!(Math.Abs(value) < LongLimit))
        {
            return false;
        }

        var (digits, places) = Digits(value);
        var total = units;
        Int128 addend = digits;
        if (places > scale)
        {
            if (places > SqlExactDecimal.ClrScale || !Extend(ref total, places - scale))
            {
                return false;
            }
        }
        else if (!Extend(ref addend, scale - places))
        {
            return false;
        }

        total += addend;
        if (Int128.Abs(total) >> DecimalBits != 0)
        {
            return false;
        }

        units = total;
        scale = Math.Max(scale, places);
        return true;
    }

    /// <summary>Compares a value with an exact integer.</summary>
    /// <param name="value">Floating operand.</param>
    /// <param name="integer">Exact operand.</param>
    /// <returns>Relative order, with NaN last.</returns>
    internal static int Compare(double value, long integer)
    {
        if (double.IsNaN(value))
        {
            return 1;
        }

        if (integer is >= -ExactIntegers and <= ExactIntegers)
        {
            return value.CompareTo((double)integer);
        }

        if (value >= LongLimit)
        {
            return 1;
        }

        // The operand is an integer that no fractional double can reach, so truncation cannot create a tie.
        return value < -LongLimit ? -1 : ((long)value).CompareTo(integer);
    }

    /// <summary>Compares a value with an exact fixed-point number.</summary>
    /// <param name="value">Floating operand.</param>
    /// <param name="exact">Exact operand.</param>
    /// <returns>Relative order, with NaN last.</returns>
    internal static int Compare(double value, decimal exact)
    {
        if (Distant(value, (double)exact) is { } order)
        {
            return order;
        }

        return Math.Abs(value) < DecimalLimit && TryDecimal(value, out var number)
            ? number.CompareTo(exact)
            : CompareParts(Parts(value), SqlExactDecimal.Parts(exact));
    }

    /// <summary>Compares a value with any exact SQL number.</summary>
    /// <param name="value">Floating operand.</param>
    /// <param name="exact">Integer or fixed-point operand.</param>
    /// <returns>Relative order, with NaN last.</returns>
    internal static int Compare(double value, object exact) => exact switch
    {
        int integer => Compare(value, integer),
        long integer => Compare(value, integer),
        decimal number => Compare(value, number),
        ExactDecimal or UInt128 or BigInteger or Int128 or ulong => CompareWide(value, exact),
        _ => Compare(value, Convert.ToInt64(exact, CultureInfo.InvariantCulture)),
    };

    /// <summary>Hashes a value like the integer or fixed-point number that equals it.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Hash.</returns>
    internal static int Hash(double value)
    {
        if (double.IsInteger(value))
        {
            if (Math.Abs(value) < DecimalLimit)
            {
                return Whole(value).GetHashCode();
            }

            return value is >= -WideLimit and < WideLimit ? ((Int128)value).GetHashCode() : value.GetHashCode();
        }

        if (!double.IsFinite(value))
        {
            return value.GetHashCode();
        }

        var (digits, scale) = Shortest(Math.Abs(value));
        if (scale <= SqlExactDecimal.ClrScale)
        {
            return Fraction(digits, scale, value < 0).GetHashCode();
        }

        return scale <= SqlExactDecimal.MaximumPrecision ? HashCode.Combine(value < 0 ? -(Int128)digits : digits, scale) : value.GetHashCode();
    }

    /// <summary>Finds the double next to an exact constant, so that a filter can compare binary values.</summary>
    /// <param name="constant">Integer, fixed-point or floating constant.</param>
    /// <returns>A double and its order relative to the constant. No other double lies between them.</returns>
    internal static (double Target, int Order) Locate(object constant)
    {
        if (constant is double real)
        {
            return (real, 0);
        }

        // The nearest double also has the nearest number, because both lie in the same rounding interval.
        var target = SqlWideMath.ToDouble(constant);
        return (target, Compare(target, constant));
    }

    /// <summary>Converts a value only when a CLR decimal holds its exact number.</summary>
    /// <param name="value">Finite value in the CLR decimal range.</param>
    /// <param name="number">Exact number.</param>
    /// <returns>Whether no digit was lost.</returns>
    internal static bool TryDecimal(double value, out decimal number)
    {
        if (double.IsInteger(value))
        {
            number = Whole(value);
            return true;
        }

        var (digits, scale) = Shortest(Math.Abs(value));
        var exact = scale <= SqlExactDecimal.ClrScale;
        number = exact ? Fraction(digits, scale, value < 0) : 0;
        return exact;
    }

    /// <summary>Finds the exact number of a value below the 64-bit range.</summary>
    /// <param name="value">Finite value.</param>
    /// <returns>Signed digits and their fractional scale.</returns>
    private static (long Digits, int Scale) Digits(double value)
    {
        if (double.IsInteger(value))
        {
            return ((long)value, 0);
        }

        var (digits, scale) = Shortest(Math.Abs(value));
        return (value < 0 ? -(long)digits : (long)digits, scale);
    }

    /// <summary>Appends zeros to a coefficient when the product stays below 127 bits.</summary>
    /// <param name="units">Coefficient in the CLR decimal range.</param>
    /// <param name="places">Zeros to append.</param>
    /// <returns>Whether the coefficient was extended.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Extend(ref Int128 units, int places)
    {
        const int safe = 9;
        if (places > safe && (places >= Factors.Length || units != (long)units))
        {
            return false;
        }

        units *= Factors[places];
        return true;
    }

    /// <summary>Finds the shortest decimal that reads back as a positive fractional value, nearest to it among equals in length.</summary>
    /// <param name="value">Positive value that is not an integer.</param>
    /// <returns>Digits without trailing zeros and their fractional scale.</returns>
    private static (ulong Digits, int Scale) Shortest(double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(value);
        var stored = (int)(bits >> FractionBits);
        const ulong hidden = 1UL << FractionBits;
        var fraction = bits & (hidden - 1);

        // A subnormal value has no hidden bit and shares the exponent of the smallest normal values.
        var significand = stored == 0 ? fraction : fraction | hidden;
        var exponent = Math.Max(stored, 1) - ExponentBias;
        var zeros = BitOperations.TrailingZeroCount(significand);
        const int shortBits = 25;
        if (FractionBits - zeros < shortBits && -exponent - zeros < Fives.Length)
        {
            // Few binary digits give an exact decimal below 15 digits, and no other decimal of that length reads back as the value.
            return ((significand >> zeros) * Fives[-exponent - zeros], -exponent - zeros);
        }

        // A power of two is closer to its lower neighbor than to its upper neighbor.
        var closer = fraction == 0 && stored > 1 ? 1 : 0;
        const int logarithmBits = 22;
        const int logarithm = 1_262_611;
        const int quarterLogarithm = 524_031;
        var scale = -(((exponent * logarithm) - (closer * quarterLogarithm)) >> logarithmBits);

        const int binaryBits = 19;
        const int binaryLogarithm = 1_741_647;
        var shift = exponent + ((scale * binaryLogarithm) >> binaryBits) + 1;
        var power = Powers[scale];
        var center = Quarters * significand;
        var odd = fraction & 1;
        var lower = Scaled(power, (center - Half + (uint)closer) << shift) + odd;
        var middle = Scaled(power, center << shift);
        var upper = Scaled(power, (center + Half) << shift) - odd;
        return Trim(Select(lower, middle, upper, ref scale), scale);
    }

    /// <summary>Selects the shortest number between two boundaries that are given in quarter units.</summary>
    /// <param name="lower">Lowest number that reads back as the value.</param>
    /// <param name="middle">Scaled value.</param>
    /// <param name="upper">Highest number that reads back as the value.</param>
    /// <param name="scale">Fractional scale, reduced when one digit less is enough.</param>
    /// <returns>Decimal digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ulong Select(ulong lower, ulong middle, ulong upper, ref int scale)
    {
        var digits = middle / Quarters;
        var shorter = digits / Radix;
        var below = lower <= Quarters * Radix * shorter;
        var above = Quarters * Radix * (shorter + 1) <= upper;
        if (below != above)
        {
            scale--;
            return above ? shorter + 1 : shorter;
        }

        below = lower <= Quarters * digits;
        above = Quarters * (digits + 1) <= upper;
        if (below != above)
        {
            return above ? digits + 1 : digits;
        }

        var half = (Quarters * digits) + Half;
        return middle > half || (middle == half && (digits & 1) != 0) ? digits + 1 : digits;
    }

    /// <summary>Multiplies by a power of ten and keeps one bit that records a remainder.</summary>
    /// <param name="power">Shifted power of ten.</param>
    /// <param name="value">Shifted boundary.</param>
    /// <returns>Highest word of the product, odd when lower bits were lost.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ulong Scaled((ulong High, ulong Low) power, ulong value)
    {
        var high = Math.BigMul(power.High, value, out var low);
        if (power.Low == 0)
        {
            return high | (low > 1 ? 1UL : 0);
        }

        var carry = Math.BigMul(power.Low, value, out _);
        var sum = unchecked(low + carry);
        high += sum < carry ? 1UL : 0;
        return high | (sum > 1 ? 1UL : 0);
    }

    /// <summary>Removes insignificant zeros in steps of 8, 4, 2 and 1 digits.</summary>
    /// <param name="digits">Nonzero digits.</param>
    /// <param name="scale">Fractional scale.</param>
    /// <returns>Shortest digits and scale.</returns>
    private static (ulong Digits, int Scale) Trim(ulong digits, int scale)
    {
        if (digits % Radix != 0)
        {
            return (digits, scale);
        }

        const int eight = 8;
        const uint eightFactor = 100_000_000;
        while (digits % eightFactor == 0)
        {
            digits /= eightFactor;
            scale -= eight;
        }

        const int four = 4;
        const uint fourFactor = 10_000;
        if (digits % fourFactor == 0)
        {
            digits /= fourFactor;
            scale -= four;
        }

        const int two = 2;
        const uint twoFactor = 100;
        if (digits % twoFactor == 0)
        {
            digits /= twoFactor;
            scale -= two;
        }

        return digits % Radix == 0 ? (digits / Radix, scale - 1) : (digits, scale);
    }

    /// <summary>Converts an integral value in the CLR decimal range.</summary>
    /// <param name="value">Integral value.</param>
    /// <returns>Exact number.</returns>
    private static decimal Whole(double value) => Math.Abs(value) < LongLimit ? (long)value : (decimal)(Int128)value;

    /// <summary>Builds a fixed-point number from its digits.</summary>
    /// <param name="digits">Unsigned coefficient.</param>
    /// <param name="scale">Fractional scale supported by CLR decimal.</param>
    /// <param name="negative">Whether the number is negative.</param>
    /// <returns>Exact number.</returns>
    private static decimal Fraction(ulong digits, int scale, bool negative)
    {
        const int word = 32;
        return new(unchecked((int)digits), unchecked((int)(digits >> word)), 0, negative, (byte)scale);
    }

    /// <summary>Decides operands that differ by more than the rounding of a conversion.</summary>
    /// <param name="value">Floating operand.</param>
    /// <param name="approximation">Exact operand after conversion to double.</param>
    /// <returns>Relative order, or null when an exact comparison is needed.</returns>
    private static int? Distant(double value, double approximation)
    {
        if (double.IsNaN(value))
        {
            return 1;
        }

        const double tolerance = 1e-14;
        var difference = value - approximation;
        return Math.Abs(difference) > Math.Abs(approximation) * tolerance ? Math.Sign(difference) : null;
    }

    /// <summary>Compares a value with an operand that needs an unbounded coefficient.</summary>
    /// <param name="value">Floating operand.</param>
    /// <param name="exact">Exact operand.</param>
    /// <returns>Relative order, with NaN last.</returns>
    private static int CompareWide(double value, object exact)
    {
        if (!double.IsFinite(value))
        {
            return double.IsNegativeInfinity(value) ? -1 : 1;
        }

        return Distant(value, SqlWideMath.ToDouble(exact)) ?? CompareParts(Parts(value), SqlExactDecimal.Parts(exact));
    }

    /// <summary>Compares two scaled integers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Relative order.</returns>
    private static int CompareParts((BigInteger Coefficient, int Scale) left, (BigInteger Coefficient, int Scale) right)
    {
        var common = Math.Max(left.Scale, right.Scale);
        return SqlExactDecimal.Rescale(left.Coefficient, left.Scale, common).CompareTo(SqlExactDecimal.Rescale(right.Coefficient, right.Scale, common));
    }

    /// <summary>Calculates the powers of ten that 64 bits hold.</summary>
    /// <returns>Powers by exponent.</returns>
    private static long[] BuildFactors()
    {
        const int count = 19;
        var factors = new long[count];
        factors[0] = 1;
        for (var index = 1; index < count; index++)
        {
            factors[index] = factors[index - 1] * Radix;
        }

        return factors;
    }

    /// <summary>Calculates the highest 128 bits of a power of ten, rounded up.</summary>
    /// <param name="exponent">Nonnegative exponent.</param>
    /// <returns>Power with the highest bit set.</returns>
    private static (ulong High, ulong Low) Power(int exponent)
    {
        const int width = 128;
        var power = SqlExactDecimal.Power(exponent);
        var shift = (int)power.GetBitLength() - width;
        var shifted = (UInt128)(shift > 0 ? ((power - 1) >> shift) + 1 : power << -shift);
        return ((ulong)(shifted >> HalfBits), (ulong)shifted);
    }

    /// <summary>Calculates normalized powers through the scale of the smallest subnormal.</summary>
    /// <returns>Shifted powers by exponent.</returns>
    private static (ulong High, ulong Low)[] BuildPowers()
    {
        const int count = 325;
        var powers = new (ulong High, ulong Low)[count];
        for (var index = 0; index < count; index++)
        {
            powers[index] = Power(index);
        }

        return powers;
    }
}
