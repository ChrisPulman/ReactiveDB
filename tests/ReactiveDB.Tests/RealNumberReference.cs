// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Calculates exact numbers of binary floating values with unbounded integers only.</summary>
internal static class RealNumberReference
{
    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Creates values whose neighbors differ only in the last bits.</summary>
    /// <param name="seed">Random seed.</param>
    /// <param name="groups">Number of independent values.</param>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Each value with two lower and two higher neighbors.</returns>
    internal static double[] Adjacent(int seed, int groups, int minimum, int maximum)
    {
        const int neighbors = 5;
        const int choices = 3;
        const int digits = 6;
        var random = new Sequence((ulong)seed * uint.MaxValue);
        var values = new List<double>(groups * neighbors);
        for (var group = 0; group < groups; group++)
        {
            var value = Math.ScaleB(1 + random.Fraction(), minimum + random.Below(maximum - minimum));
            if (group % choices == 0)
            {
                // Short decimals are the values that applications write.
                value = double.Parse(value.ToString($"E{random.Below(digits)}", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            }

            value = random.Below(choices) == 0 ? value : -value;
            value = Math.BitDecrement(Math.BitDecrement(value));
            for (var neighbor = 0; neighbor < neighbors; neighbor++)
            {
                values.Add(value);
                value = Math.BitIncrement(value);
            }
        }

        return [.. values];
    }

    /// <summary>Writes the shortest text of a value.</summary>
    /// <param name="value">Tested value.</param>
    /// <returns>Text that reads back as the value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Finds the exact number: the integer itself, or the shortest decimal that reads back as the value.</summary>
    /// <param name="value">Finite value.</param>
    /// <returns>Coefficient and power of ten.</returns>
    /// <exception cref="InvalidOperationException">No decimal of 17 digits reads back as the value.</exception>
    /// <remarks>Runtime text is no reference: .NET 10.0.13 writes 2^-25 and 2^-958 with the digits of their lower neighbors.</remarks>
    internal static (BigInteger Coefficient, int Exponent) Exact(double value)
    {
        if (double.IsInteger(value))
        {
            return (new BigInteger(value), 0);
        }

        const int most = 17;
        var magnitude = Math.Abs(value);
        var highest = (int)Math.Floor(Math.Log10(magnitude));
        for (var digits = 1; digits <= most; digits++)
        {
            if (Nearest(magnitude, highest + 1 - digits) is { } coefficient)
            {
                return (value < 0 ? -coefficient : coefficient, highest + 1 - digits);
            }
        }

        throw new InvalidOperationException("Every double has a decimal of 17 digits.");
    }

    /// <summary>Compares two exact numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Minus one, zero or one.</returns>
    internal static int Compare((BigInteger Coefficient, int Exponent) left, (BigInteger Coefficient, int Exponent) right)
    {
        var common = Math.Min(left.Exponent, right.Exponent);
        return (left.Coefficient * BigInteger.Pow(Radix, left.Exponent - common)).CompareTo(right.Coefficient * BigInteger.Pow(Radix, right.Exponent - common));
    }

    /// <summary>Writes an exact number as a fixed-point literal.</summary>
    /// <param name="number">Coefficient and power of ten.</param>
    /// <returns>Digits without an exponent.</returns>
    internal static string Literal((BigInteger Coefficient, int Exponent) number)
    {
        if (number.Exponent >= 0)
        {
            return (number.Coefficient * BigInteger.Pow(Radix, number.Exponent)).ToString(CultureInfo.InvariantCulture);
        }

        var digits = BigInteger.Abs(number.Coefficient).ToString(CultureInfo.InvariantCulture).PadLeft(1 - number.Exponent, '0');
        var point = digits.Length + number.Exponent;
        return $"{(number.Coefficient.Sign < 0 ? "-" : string.Empty)}{digits[..point]}.{digits[point..]}";
    }

    /// <summary>Finds the decimal next to a value when it reads back as that value.</summary>
    /// <param name="value">Positive value that is not an integer.</param>
    /// <param name="exponent">Power of ten of the last digit.</param>
    /// <returns>Coefficient, or null when no multiple of the power rounds to the value.</returns>
    private static BigInteger? Nearest(double value, int exponent)
    {
        // Both boundaries are halfway to a neighbor, so they are integers in units of half the smallest double.
        var numerator = BigInteger.Pow(Radix, Math.Max(-exponent, 0));
        var denominator = (Units(1) * BigInteger.Pow(Radix, Math.Max(exponent, 0))) << 1;
        var center = (Units(value) << 1) * numerator;
        var lower = (Units(value) + Units(Math.BitDecrement(value))) * numerator;
        var upper = (Units(value) + Units(Math.BitIncrement(value))) * numerator;
        var even = long.IsEvenInteger(BitConverter.DoubleToInt64Bits(value));
        var below = BigInteger.DivRem(center, denominator, out var remainder);
        var middle = (remainder << 1).CompareTo(denominator);
        var up = middle > 0 || (middle == 0 && !below.IsEven);
        var nearest = up ? below + 1 : below;
        if (Inside(nearest * denominator))
        {
            return nearest;
        }

        // The upper half of the interval of a power of two is wider.
        var other = up ? below : below + 1;
        return Inside(other * denominator) ? other : null;

        bool Inside(BigInteger number) => even ? number >= lower && number <= upper : number > lower && number < upper;
    }

    /// <summary>Counts the smallest positive doubles in a value.</summary>
    /// <param name="value">Nonnegative value.</param>
    /// <returns>Exact multiple.</returns>
    private static BigInteger Units(double value)
    {
        const int fractionBits = 52;
        var bits = BitConverter.DoubleToInt64Bits(value);
        var stored = (int)(bits >> fractionBits);
        var fraction = bits & ((1L << fractionBits) - 1);
        return stored == 0 ? fraction : (BigInteger)(fraction | (1L << fractionBits)) << (stored - 1);
    }

    /// <summary>Repeatable numbers for test values.</summary>
    /// <param name="state">Initial state.</param>
    private sealed class Sequence(ulong state)
    {
        /// <summary>Previous number.</summary>
        private ulong _state = state;

        /// <summary>Creates a fraction.</summary>
        /// <returns>Number from zero to below one.</returns>
        internal double Fraction()
        {
            const int unused = 11;
            const int digits = -53;
            return Math.ScaleB(Next() >> unused, digits);
        }

        /// <summary>Creates a whole number.</summary>
        /// <param name="limit">Exclusive limit.</param>
        /// <returns>Number from zero to below the limit.</returns>
        internal int Below(int limit) => (int)(Next() % (ulong)limit);

        /// <summary>Advances the sequence.</summary>
        /// <returns>All bits of the next number.</returns>
        private ulong Next() => _state = SqlSampleRandom.Mix(_state + 1);
    }
}
