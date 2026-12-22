// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Validates and regenerates portable numeric CHECK constants.</summary>
internal static class SqliteCheckNumber
{
    /// <summary>Largest integer fitting the binary64 significand.</summary>
    private const ulong MaxSignificand = (1UL << 53) - 1;

    /// <summary>Bound the input before decimal parsing to avoid any rounding.</summary>
    private const int MaxFractionLength = 29;

    /// <summary>Appends a canonical constant only after its exact value is validated.</summary>
    /// <param name="sql">Destination SQL.</param>
    /// <param name="token">Unsigned SQLite token.</param>
    /// <param name="negative">Whether a separate minus sign was present.</param>
    /// <param name="real">Whether the destination uses binary64 values.</param>
    /// <returns>Whether the value is portable.</returns>
    internal static bool Append(StringBuilder sql, string token, bool negative, bool real)
    {
        if (token.Contains('.'))
        {
            return real && Fraction(sql, token, negative);
        }

        if (!ulong.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var magnitude)
            || magnitude > (negative ? (ulong)long.MaxValue + 1 : long.MaxValue)
            || (real && (UInt128)(double)magnitude != magnitude))
        {
            return false;
        }

        if (negative)
        {
            _ = sql.Append('-');
        }

        _ = sql.Append(CultureInfo.InvariantCulture, $"{magnitude}");
        return true;
    }

    /// <summary>Accepts only decimal fractions with an exact binary64 representation.</summary>
    /// <param name="sql">Destination SQL.</param>
    /// <param name="token">Unsigned token with a decimal point.</param>
    /// <param name="negative">Whether the literal is negative.</param>
    /// <returns>Whether the fraction was emitted.</returns>
    private static bool Fraction(StringBuilder sql, string token, bool negative)
    {
        if (token.Length > MaxFractionLength
            || !decimal.TryParse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || !Exact(value))
        {
            return false;
        }

        if (negative)
        {
            _ = sql.Append('-');
        }

        _ = sql.Append(CultureInfo.InvariantCulture, $"{value}");
        return true;
    }

    /// <summary>Removes factors of five from the decimal denominator and checks the remaining significand.</summary>
    /// <param name="value">Nonnegative decimal magnitude.</param>
    /// <returns>Whether the rational value is exact in binary64.</returns>
    private static bool Exact(decimal value)
    {
        const int highWord = 2;
        const int wordBits = 32;
        const int decimalWords = 4;
        const int denominatorFactor = 5;
        Span<int> bits = stackalloc int[decimalWords];
        _ = decimal.GetBits(value, bits);
        var coefficient = (UInt128)(uint)bits[0] | ((UInt128)(uint)bits[1] << wordBits) | ((UInt128)(uint)bits[highWord] << (wordBits * highWord));
        for (var index = 0; index < value.Scale; index++)
        {
            if (coefficient % denominatorFactor != 0)
            {
                return false;
            }

            coefficient /= denominatorFactor;
        }

        while (coefficient > MaxSignificand && UInt128.IsEvenInteger(coefficient))
        {
            coefficient >>= 1;
        }

        return coefficient <= MaxSignificand;
    }
}
