// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses percentages and computes exact row counts without intermediate decimal rounding.</summary>
internal static class SqlPercentage
{
    /// <summary>Percentage of all rows.</summary>
    private const int Whole = 100;

    /// <summary>Parses an unsigned percentage and detects digits discarded by decimal parsing.</summary>
    /// <param name="text">Numeric token without its unit.</param>
    /// <returns>Exactly represented percentage in the closed interval from zero to 100.</returns>
    /// <exception cref="FormatException">The percentage is outside the range or precision of decimal.</exception>
    internal static decimal Parse(ReadOnlySpan<char> text)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || value > Whole)
        {
            throw new FormatException("Percentage must be between zero and 100.");
        }

        var point = text.IndexOf('.');
        if (point >= 0 && text[(point + 1)..].TrimEnd('0').Length > value.Scale)
        {
            throw new FormatException("Percentage is outside the supported precision.");
        }

        return value;
    }

    /// <summary>Computes the page or sample size from the original decimal coefficient.</summary>
    /// <param name="rows">Nonnegative source cardinality.</param>
    /// <param name="percent">Validated percentage.</param>
    /// <param name="nearest">Round half up for a reservoir sample, otherwise truncate for LIMIT.</param>
    /// <returns>Requested number of rows.</returns>
    internal static int Count(int rows, decimal percent, bool nearest)
    {
        const int half = Whole / 2;
        if (percent.Scale == 0)
        {
            return (int)((((long)rows * (int)percent) + (nearest ? half : 0)) / Whole);
        }

        var (coefficient, denominator) = Ratio(percent);

        // A 96-bit coefficient times a 31-bit count leaves a spare bit for the rounding adjustment.
        var numerator = coefficient * (uint)rows;
        return (int)((nearest ? numerator + (denominator >> 1) : numerator) / denominator);
    }

    /// <summary>Builds the binary inclusion boundary for a percentage strictly between zero and 100.</summary>
    /// <param name="percent">Validated interior percentage.</param>
    /// <returns>The probability multiplied by two to the power 128, rounded down.</returns>
    internal static UInt128 Threshold(decimal percent)
    {
        const int digitBits = 16;
        const int totalBits = 128;
        var (remainder, denominator) = Ratio(percent);
        UInt128 boundary = 0;
        for (var shift = totalBits - digitBits; shift >= 0 && remainder != 0; shift -= digitBits)
        {
            // The denominator is at most 10^30, so shifting the remainder by 16 bits fits.
            var (digit, next) = UInt128.DivRem(remainder << digitBits, denominator);
            boundary |= digit << shift;
            remainder = next;
        }

        return boundary;
    }

    /// <summary>Decomposes an unsigned percentage into the numerator and denominator of its probability.</summary>
    /// <param name="percent">Validated percentage.</param>
    /// <returns>Exact fraction, with the percent unit included in the denominator.</returns>
    private static (UInt128 Coefficient, UInt128 Denominator) Ratio(decimal percent)
    {
        const int words = 4;
        const int high = 2;
        const int wordBits = 32;
        const int radix = 10;
        Span<int> parts = stackalloc int[words];
        _ = decimal.GetBits(percent, parts);
        var coefficient = ((UInt128)unchecked((uint)parts[high]) << (wordBits * high))
            | ((UInt128)unchecked((uint)parts[1]) << wordBits)
            | unchecked((uint)parts[0]);
        UInt128 denominator = Whole;
        for (var i = 0; i < percent.Scale; i++)
        {
            denominator *= radix;
        }

        return (coefficient, denominator);
    }
}
