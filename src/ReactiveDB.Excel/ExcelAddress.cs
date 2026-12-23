// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A one-based worksheet cell address.</summary>
/// <param name="Column">One-based column number.</param>
/// <param name="Row">One-based row number.</param>
[System.Diagnostics.DebuggerDisplay("Column = {Column}, Row = {Row}")]
internal readonly record struct ExcelAddress(int Column, int Row)
{
    /// <summary>Parses a bounded A1-style worksheet address.</summary>
    /// <param name="value">The address to parse.</param>
    /// <param name="address">The parsed address when successful.</param>
    /// <returns>Whether the address is valid.</returns>
    internal static bool TryParse(ReadOnlySpan<char> value, out ExcelAddress address)
    {
        var column = ParseColumn(ref value);
        var row = ParseRow(value);
        address = new(column, row);
        return column != 0 && row != 0;
    }

    /// <summary>Consumes an optional absolute marker and the column letters.</summary>
    /// <param name="value">Address updated to the row component.</param>
    /// <returns>One-based column or zero on failure.</returns>
    private static int ParseColumn(ref ReadOnlySpan<char> value)
    {
        const int maximumColumn = 16_384;
        const int alphabetLength = 26;
        if (value.StartsWith("$", StringComparison.Ordinal))
        {
            value = value[1..];
        }

        var column = 0;
        while (!value.IsEmpty && char.IsAsciiLetter(value[0]))
        {
            column = (column * alphabetLength) + char.ToUpperInvariant(value[0]) - 'A' + 1;
            if (column > maximumColumn)
            {
                return 0;
            }

            value = value[1..];
        }

        return column;
    }

    /// <summary>Validates the optional absolute marker and positive ASCII row number.</summary>
    /// <param name="value">Remaining characters.</param>
    /// <returns>One-based row or zero on failure.</returns>
    private static int ParseRow(ReadOnlySpan<char> value)
    {
        const int maximumRow = 1_048_576;
        const int radix = 10;
        if (value.StartsWith("$", StringComparison.Ordinal))
        {
            value = value[1..];
        }

        if (value.IsEmpty || value[0] == '0')
        {
            return 0;
        }

        var row = 0;
        foreach (var character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return 0;
            }

            row = (row * radix) + character - '0';
            if (row > maximumRow)
            {
                return 0;
            }
        }

        return row;
    }
}
