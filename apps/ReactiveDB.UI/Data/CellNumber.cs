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
            count += count == 0 && character is '0' or '-' or '.' ? 0 : 1;
        }

        return count;
    }
}
