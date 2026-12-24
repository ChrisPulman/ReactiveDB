// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates structured table names for workbook export.</summary>
internal static class ExcelTableName
{
    /// <summary>Maximum length of a table name.</summary>
    private const int MaximumLength = 255;

    /// <summary>Determines whether a name is valid and does not resemble a reserved cell reference.</summary>
    /// <param name="name">Non-null candidate table name.</param>
    /// <returns>Whether the name is valid for export.</returns>
    internal static bool IsValid(string name)
    {
        if (name.Length is 0 or > MaximumLength || (!char.IsLetter(name[0]) && name[0] != '_'))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character) && character is not '_' and not '.')
            {
                return false;
            }
        }

        return !ExcelAddress.TryParse(name.AsSpan(), out _) && !IsReservedReference(name.AsSpan());
    }

    /// <summary>Recognizes reserved row and column markers and R1C1-style references.</summary>
    /// <param name="name">Candidate name.</param>
    /// <returns>Whether the name is a reserved reference.</returns>
    private static bool IsReservedReference(ReadOnlySpan<char> name)
    {
        if (name.Length == 1)
        {
            return name[0] is 'R' or 'r' or 'C' or 'c';
        }

        if (name[0] is not 'R' and not 'r')
        {
            return false;
        }

        var column = name.IndexOfAny('C', 'c');
        return column >= 0 && Digits(name[1..column]) && Digits(name[(column + 1)..]);
    }

    /// <summary>Checks an optional row or column number.</summary>
    /// <param name="value">The part between reference markers or following the final marker.</param>
    /// <returns>Whether the component is empty or decimal.</returns>
    private static bool Digits(ReadOnlySpan<char> value) => !value.ContainsAnyExceptInRange('0', '9');
}
