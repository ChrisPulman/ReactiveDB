// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Xml;

namespace ReactiveDB;

/// <summary>Recognizes static, sheet-qualified absolute worksheet references.</summary>
internal static class ExcelDefinedRange
{
    /// <summary>Maximum worksheet name length.</summary>
    private const int MaximumNameLength = 31;

    /// <summary>Shortest fully absolute A1 address.</summary>
    private const int MinimumAddressLength = 4;

    /// <summary>Maximum encoded qualifier and bounded absolute rectangle length.</summary>
    private const int MaximumExpressionLength = 90;

    /// <summary>Characters prohibited in worksheet names.</summary>
    private const string Forbidden = ":\\/?*[]\r\n\t";

    /// <summary>Parses a static absolute cell or rectangular range reference.</summary>
    /// <param name="expression">Defined-name expression.</param>
    /// <param name="sheetName">Unescaped worksheet name, or empty on failure.</param>
    /// <param name="range">Original absolute range, or empty on failure.</param>
    /// <returns>Whether the expression is a supported static reference.</returns>
    internal static bool TryParse(string? expression, out string sheetName, out string range)
    {
        sheetName = string.Empty;
        range = string.Empty;
        if (string.IsNullOrEmpty(expression) || expression.Length > MaximumExpressionLength)
        {
            return false;
        }

        var quoted = expression[0] == '\'';
        var end = quoted ? QuotedEnd(expression) : expression.IndexOf('!');
        if (end < 0)
        {
            return false;
        }

        var separator = quoted ? end + 1 : end;
        if (separator >= expression.Length || expression[separator] != '!')
        {
            return false;
        }

        var address = expression.AsSpan(separator + 1);
        if (!Range(address) || !Sheet(expression, quoted, end, out var sheet))
        {
            return false;
        }

        sheetName = sheet;
        range = address.ToString();
        return true;
    }

    /// <summary>Decodes and validates a quoted or unquoted worksheet identifier.</summary>
    /// <param name="expression">Complete expression.</param>
    /// <param name="quoted">Whether the name is quoted.</param>
    /// <param name="end">Closing quote or separator offset.</param>
    /// <param name="sheet">Decoded worksheet name.</param>
    /// <returns>Whether a valid worksheet identifier was found.</returns>
    private static bool Sheet(string expression, bool quoted, int end, out string sheet)
    {
        sheet = string.Empty;
        if (!quoted)
        {
            var name = expression.AsSpan(0, end);
            if (!ValidName(name) || !BareName(name))
            {
                return false;
            }

            sheet = name.ToString();
            return true;
        }

        // QuotedEnd has already verified that every internal apostrophe is doubled.
        Span<char> buffer = stackalloc char[MaximumExpressionLength];
        var length = 0;
        for (var index = 1; index < end; index++)
        {
            var character = expression[index];
            buffer[length] = character;
            length++;
            if (character == '\'')
            {
                index++;
            }
        }

        var text = buffer[..length];
        if (!ValidName(text))
        {
            return false;
        }

        sheet = text.ToString();
        return true;
    }

    /// <summary>Finds the closing worksheet quote, skipping doubled apostrophes.</summary>
    /// <param name="expression">Complete expression beginning with an apostrophe.</param>
    /// <returns>Closing quote offset, or minus one when missing.</returns>
    private static int QuotedEnd(string expression)
    {
        for (var index = 1; index < expression.Length; index++)
        {
            if (expression[index] != '\'')
            {
                continue;
            }

            if (index + 1 < expression.Length && expression[index + 1] == '\'')
            {
                index++;
                continue;
            }

            return index;
        }

        return -1;
    }

    /// <summary>Checks worksheet name restrictions without throwing.</summary>
    /// <param name="name">Decoded worksheet name.</param>
    /// <returns>Whether the name is valid.</returns>
    private static bool ValidName(ReadOnlySpan<char> name)
    {
        if (name.IsWhiteSpace() || name.Length > MaximumNameLength || name[0] == '\'' || name[^1] == '\'')
        {
            return false;
        }

        return ValidCharacters(name);
    }

    /// <summary>Rejects characters that cannot appear in a worksheet name.</summary>
    /// <param name="name">Nonempty worksheet name.</param>
    /// <returns>Whether all characters are valid.</returns>
    private static bool ValidCharacters(ReadOnlySpan<char> name)
    {
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (char.IsHighSurrogate(character) && index + 1 < name.Length && char.IsLowSurrogate(name[index + 1]))
            {
                index++;
                continue;
            }

            if (char.IsControl(character) || !XmlConvert.IsXmlChar(character) || Forbidden.Contains(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks characters allowed in an unquoted worksheet identifier.</summary>
    /// <param name="name">Worksheet name.</param>
    /// <returns>Whether every character is a letter, digit, underscore or dot.</returns>
    private static bool BareName(ReadOnlySpan<char> name)
    {
        foreach (var character in name.EnumerateRunes())
        {
            if (!Rune.IsLetterOrDigit(character) && character.Value is not ('_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates the absolute cell or ordered rectangle.</summary>
    /// <param name="value">Range portion of the expression.</param>
    /// <returns>Whether every address is absolute and within worksheet bounds.</returns>
    private static bool Range(ReadOnlySpan<char> value)
    {
        var separator = value.IndexOf(':');
        return separator < 0
            ? Absolute(value, out _)
            : Absolute(value[..separator], out var first)
                && Absolute(value[(separator + 1)..], out var last)
                && first.Column <= last.Column && first.Row <= last.Row;
    }

    /// <summary>Validates both absolute markers and the bounded A1 coordinate.</summary>
    /// <param name="value">One address.</param>
    /// <param name="address">Parsed coordinate when valid.</param>
    /// <returns>Whether the address is fully absolute.</returns>
    private static bool Absolute(ReadOnlySpan<char> value, out ExcelAddress address)
    {
        address = default;
        return value.Length >= MinimumAddressLength && value[0] == '$' && value[1..].IndexOf('$') >= 0 && ExcelAddress.TryParse(value, out address);
    }
}
