// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data;

/// <summary>Formats numbers that need more than their own conversion to text.</summary>
internal static class CellNumber
{
    /// <summary>Significant digits of a decimal that only a computation fills, such as an average of real numbers.</summary>
    private const int ComputedDigits = 27;

    /// <summary>Digits that a real number always keeps.</summary>
    private const int RealDigits = 15;

    /// <summary>Significant digits of a number that is easy to read.</summary>
    private const int LongestDigits = 8;

    /// <summary>Significant digits of a rounded number.</summary>
    private const int RoundedDigits = 6;

    /// <summary>Decimals that a rounded number always keeps, because they can be cents.</summary>
    private const int FewestDecimals = 2;

    /// <summary>Decimal base.</summary>
    private const int Base = 10;

    /// <summary>Formats a decimal without the noise left by a computation on real numbers.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Exact text, or the shortest text of the real number that the value stands for.</returns>
    internal static string Display(decimal value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        var point = text.IndexOf('.');
        if (point is < 0 or > RealDigits || Digits(text) < ComputedDigits)
        {
            return text;
        }

        // A real number keeps fifteen digits, so a shorter result means that the remaining digits were only noise.
        var real = double.Parse(text, CultureInfo.InvariantCulture);
        var rounded = Plain(real.ToString("G15", CultureInfo.InvariantCulture));
        return Digits(rounded) < RealDigits ? rounded : Plain(real.ToString("R", CultureInfo.InvariantCulture));
    }

    /// <summary>Formats a number for reading when it has more digits than anybody reads, such as a calculated distance.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A rounded text, or null for other values and for numbers that are short enough.</returns>
    internal static string? Rounded(object? value)
    {
        if (value is not (double or float or decimal))
        {
            return null;
        }

        var text = value is decimal exact ? Display(exact) : CellText.Format(value);
        var point = text.IndexOf('.');
        if (point < 0 || Digits(text) <= LongestDigits || !decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        var size = Math.Abs(number);
        if (size < 1)
        {
            // The zeros after the point say how small the number is, so they do not count.
            return Plain(((double)number).ToString("G6", CultureInfo.InvariantCulture));
        }

        var whole = decimal.Truncate(size).ToString(CultureInfo.InvariantCulture).Length;
        return decimal.Round(number, Math.Max(FewestDecimals, RoundedDigits - whole)).ToString("0.######", CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a whole number with separators for thousands.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The text, or null for other values.</returns>
    internal static string? Grouped(object? value) => value switch
    {
        long number => number.ToString("N0", CultureInfo.CurrentCulture),
        int number => number.ToString("N0", CultureInfo.CurrentCulture),
        _ => null,
    };

    /// <summary>Formats an integer with a decimal scale.</summary>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="scale">Digits after the point.</param>
    /// <returns>Exact decimal text.</returns>
    internal static string Scaled(BigInteger value, int scale)
    {
        if (scale <= 0)
        {
            return (value * BigInteger.Pow(Base, -scale)).ToString(CultureInfo.InvariantCulture);
        }

        var digits = BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).PadLeft(scale + 1, '0');
        return $"{(value.Sign < 0 ? "-" : string.Empty)}{digits.AsSpan(0, digits.Length - scale)}.{digits.AsSpan(digits.Length - scale)}";
    }

    /// <summary>Removes an exponent.</summary>
    /// <param name="text">Text of a real number.</param>
    /// <returns>Digits only.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Plain(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);

    /// <summary>Counts significant digits.</summary>
    /// <param name="text">Decimal text.</param>
    /// <returns>Digits after leading zeros.</returns>
    private static int Digits(string text)
    {
        var count = 0;
        foreach (var character in text)
        {
            count += character is '-' or '.' || (count == 0 && character is '0') ? 0 : 1;
        }

        return count;
    }
}
