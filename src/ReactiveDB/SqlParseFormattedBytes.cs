// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses human-readable byte counts into unsigned byte sizes.</summary>
internal static class SqlParseFormattedBytes
{
    /// <summary>Decimal unit base.</summary>
    private const decimal DecimalBase = 1000M;

    /// <summary>Binary unit base.</summary>
    private const decimal BinaryBase = 1024M;

    /// <summary>Supported unit names and their byte multipliers.</summary>
    private static readonly Dictionary<string, decimal> Multipliers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["B"] = 1M,
        ["BYTE"] = 1M,
        ["BYTES"] = 1M,
        ["K"] = DecimalBase,
        ["KB"] = DecimalBase,
        ["KILOBYTE"] = DecimalBase,
        ["KILOBYTES"] = DecimalBase,
        ["M"] = DecimalBase * DecimalBase,
        ["MB"] = DecimalBase * DecimalBase,
        ["MEGABYTE"] = DecimalBase * DecimalBase,
        ["MEGABYTES"] = DecimalBase * DecimalBase,
        ["G"] = DecimalBase * DecimalBase * DecimalBase,
        ["GB"] = DecimalBase * DecimalBase * DecimalBase,
        ["GIGABYTE"] = DecimalBase * DecimalBase * DecimalBase,
        ["GIGABYTES"] = DecimalBase * DecimalBase * DecimalBase,
        ["T"] = DecimalBase * DecimalBase * DecimalBase * DecimalBase,
        ["TB"] = DecimalBase * DecimalBase * DecimalBase * DecimalBase,
        ["TERABYTE"] = DecimalBase * DecimalBase * DecimalBase * DecimalBase,
        ["TERABYTES"] = DecimalBase * DecimalBase * DecimalBase * DecimalBase,
        ["KIB"] = BinaryBase,
        ["MIB"] = BinaryBase * BinaryBase,
        ["GIB"] = BinaryBase * BinaryBase * BinaryBase,
        ["TIB"] = BinaryBase * BinaryBase * BinaryBase * BinaryBase,
    };

    /// <summary>Parses a size with a decimal or binary unit, truncating fractional bytes.</summary>
    /// <param name="value">Input string.</param>
    /// <returns>Unsigned number of bytes.</returns>
    /// <exception cref="FormatException">The input is not a valid size.</exception>
    /// <exception cref="OverflowException">The byte count exceeds the unsigned range.</exception>
    internal static ulong Parse(object value)
    {
        if (value is not string text)
        {
            throw new FormatException("PARSE_FORMATTED_BYTES requires a string.");
        }

        var input = text.AsSpan().TrimStart();
        var end = 0;
        while (end < input.Length && IsNumberCharacter(input[end]))
        {
            end++;
        }

        if (!decimal.TryParse(input[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || number < 0)
        {
            throw new FormatException("Invalid byte size number.");
        }

        var unit = input[end..].TrimStart();
        var unitEnd = 0;
        while (unitEnd < unit.Length && !char.IsWhiteSpace(unit[unitEnd]))
        {
            unitEnd++;
        }

        if (!Multipliers.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(unit[..unitEnd], out var multiplier))
        {
            throw new FormatException("Unknown byte size unit.");
        }

        return checked((ulong)(number * multiplier));
    }

    /// <summary>Identifies a character allowed in a size number.</summary>
    /// <param name="value">Input character.</param>
    /// <returns>Whether the character belongs to a number.</returns>
    private static bool IsNumberCharacter(char value) => value is >= '0' and <= '9' or '.' or 'e' or 'E' or '-';
}
