// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Scans column operation calls without compiling or evaluating a regular expression.</summary>
internal static class SqlColumnCalls
{
    /// <summary>Finds the next call outside SQL literals and quoted identifiers.</summary>
    /// <param name="text">SQL expression, or an empty span.</param>
    /// <param name="cursor">Search position, advanced past the opening parenthesis on success.</param>
    /// <param name="index">Keyword position, or minus one when exhausted.</param>
    /// <returns>Whether a column operation call was found.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cursor is outside the input.</exception>
    internal static bool TryNext(ReadOnlySpan<char> text, ref int cursor, out int index)
    {
        var remaining = text[cursor..];
        for (var position = 0; position < remaining.Length; position++)
        {
            var current = remaining[position];
            if (current is '\'' or '"')
            {
                SkipQuoted(remaining, ref position);
                continue;
            }

            var absolute = cursor + position;
            if (absolute > 0 && IsWord(text[absolute - 1]))
            {
                continue;
            }

            var suffix = remaining[position..];
            var length = KeywordLength(suffix);
            if (length == 0)
            {
                continue;
            }

            var open = SkipWhitespace(remaining, position + length);
            if (open >= remaining.Length || remaining[open] != '(')
            {
                continue;
            }

            index = absolute;
            cursor += open + 1;
            return true;
        }

        index = -1;
        cursor = text.Length;
        return false;
    }

    /// <summary>Skips doubled SQL quote escapes and unterminated quoted text.</summary>
    /// <param name="text">Input span.</param>
    /// <param name="position">Opening quote position, advanced to the closing quote or end.</param>
    private static void SkipQuoted(ReadOnlySpan<char> text, ref int position)
    {
        var quote = text[position];
        for (position++; position < text.Length; position++)
        {
            if (text[position] != quote)
            {
                continue;
            }

            if (position + 1 < text.Length && text[position + 1] == quote)
            {
                position++;
                continue;
            }

            return;
        }
    }

    /// <summary>Returns the invariant column operation keyword length.</summary>
    /// <param name="text">Input at a possible keyword boundary.</param>
    /// <returns>Keyword length, or zero when no keyword matches.</returns>
    private static int KeywordLength(ReadOnlySpan<char> text)
    {
        if (text.StartsWith("COLUMNS", StringComparison.OrdinalIgnoreCase))
        {
            return "COLUMNS".Length;
        }

        // Invariant regex casing also folds the Kelvin sign to K.
        return text.StartsWith("UNPACK", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("UNPAC\u212a", StringComparison.OrdinalIgnoreCase)
            ? "UNPACK".Length
            : 0;
    }

    /// <summary>Advances past whitespace after a possible keyword.</summary>
    /// <param name="text">Input span.</param>
    /// <param name="position">Position following the keyword.</param>
    /// <returns>The next non-whitespace position or input length.</returns>
    private static int SkipWhitespace(ReadOnlySpan<char> text, int position)
    {
        while (position < text.Length && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }

    /// <summary>Preserves the Unicode word boundary used for column operation keywords.</summary>
    /// <param name="value">Preceding character.</param>
    /// <returns>Whether the character belongs to a regex word.</returns>
    private static bool IsWord(char value) => value is '\u200c' or '\u200d' || char.GetUnicodeCategory(value) is
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
        or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark
        or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.ConnectorPunctuation;
}
