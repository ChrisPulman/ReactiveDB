// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Extracts conservative advisory filters from a complete SQL predicate.</summary>
internal static class SqlApplicationFilters
{
    /// <summary>Extracts supported top-level conjuncts without changing residual evaluation.</summary>
    /// <param name="filter">SQL predicate text.</param>
    /// <param name="columns">Declared output columns.</param>
    /// <returns>Safe hints, or an empty array when the predicate is ambiguous.</returns>
    internal static ApplicationTableFilter[] Parse(string filter, IReadOnlyList<ApplicationTableColumn> columns)
    {
        if (!Split(filter, out var parts))
        {
            return [];
        }

        var result = new List<ApplicationTableFilter>();
        foreach (var part in parts)
        {
            if (!TryParse(part, columns, out var hint))
            {
                // A later comparison must not hide an earlier expression's error.
                break;
            }

            result.Add(hint!);
        }

        return [.. result];
    }

    /// <summary>Splits top-level conjunctions, rejecting ambiguous SQL constructs.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="parts">Conjuncts.</param>
    /// <returns>Whether the split is safe.</returns>
    private static bool Split(string text, out List<string> parts)
    {
        parts = [];
        var start = 0;
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (!ScanPart(text, ref i, ref start, ref depth, parts))
            {
                return false;
            }
        }

        if (depth != 0 || string.IsNullOrWhiteSpace(text[start..]))
        {
            return false;
        }

        parts.Add(text[start..]);
        return true;
    }

    /// <summary>Scans one predicate token or delimiter.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">Current position, advanced past a token.</param>
    /// <param name="start">Current conjunct start.</param>
    /// <param name="depth">Parenthesis depth.</param>
    /// <param name="parts">Collected conjuncts.</param>
    /// <returns>Whether the token is safe.</returns>
    private static bool ScanPart(string text, ref int index, ref int start, ref int depth, List<string> parts)
    {
        var c = text[index];
        if (c == '\'')
        {
            return SkipString(text, ref index);
        }

        if (IsUnsafeCharacter(text, index))
        {
            return false;
        }

        if (char.IsAsciiLetter(c) || c == '_')
        {
            return SplitWord(text, ref index, ref start, depth, parts);
        }

        if (c == '(')
        {
            depth++;
        }
        else if (c == ')')
        {
            depth--;
        }

        return depth >= 0;
    }

    /// <summary>Rejects delimiters and comments whose interpretation is not handled here.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">Character position.</param>
    /// <returns>Whether the character begins an ambiguous construct.</returns>
    private static bool IsUnsafeCharacter(string text, int index)
    {
        var c = text[index];
        return c is '"' or '`' or '[' or ']' or ';'
            || (index + 1 < text.Length && ((c == '-' && text[index + 1] == '-') || (c == '/' && text[index + 1] == '*')));
    }

    /// <summary>Handles a word and records top-level conjunction boundaries.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">Word position, advanced to its end.</param>
    /// <param name="start">Current conjunct start.</param>
    /// <param name="depth">Parenthesis depth.</param>
    /// <param name="parts">Collected conjuncts.</param>
    /// <returns>Whether the word preserves a safe split.</returns>
    private static bool SplitWord(string text, ref int index, ref int start, int depth, List<string> parts)
    {
        var wordStart = index;
        while (index + 1 < text.Length && IsWord(text[index + 1]))
        {
            index++;
        }

        var word = text.AsSpan(wordStart, index - wordStart + 1);
        if (IsUnsafeWord(word))
        {
            return false;
        }

        if (depth != 0 || !word.Equals("AND", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(text[start..wordStart]))
        {
            return false;
        }

        parts.Add(text[start..wordStart]);
        start = index + 1;
        return true;
    }

    /// <summary>Skips an SQL string, including doubled quote escapes.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="index">Opening quote, updated to its closing quote.</param>
    /// <returns>Whether a closing quote was found.</returns>
    private static bool SkipString(string text, ref int index)
    {
        index++;
        while (index < text.Length)
        {
            if (text[index] != '\'')
            {
                index++;
                continue;
            }

            if (index + 1 >= text.Length || text[index + 1] != '\'')
            {
                return true;
            }

            const int escapedQuoteLength = 2;
            index += escapedQuoteLength;
        }

        return false;
    }

    /// <summary>Recognizes words that invalidate a conjunctive interpretation.</summary>
    /// <param name="word">Unquoted SQL word.</param>
    /// <returns>Whether the word is unsafe to split.</returns>
    private static bool IsUnsafeWord(ReadOnlySpan<char> word) =>
        word.Equals("OR", StringComparison.OrdinalIgnoreCase) || word.Equals("BETWEEN", StringComparison.OrdinalIgnoreCase)
        || word.Equals("CASE", StringComparison.OrdinalIgnoreCase) || word.Equals("WHEN", StringComparison.OrdinalIgnoreCase)
        || word.Equals("THEN", StringComparison.OrdinalIgnoreCase) || word.Equals("ELSE", StringComparison.OrdinalIgnoreCase)
        || word.Equals("END", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes characters in an unquoted identifier or number.</summary>
    /// <param name="value">Character.</param>
    /// <returns>Whether it belongs to a word.</returns>
    private static bool IsWord(char value) => char.IsAsciiLetterOrDigit(value) || value == '_';

    /// <summary>Parses one complete simple comparison.</summary>
    /// <param name="part">Conjunct.</param>
    /// <param name="columns">Declared columns.</param>
    /// <param name="hint">Parsed hint.</param>
    /// <returns>Whether the comparison is supported.</returns>
    private static bool TryParse(string part, IReadOnlyList<ApplicationTableColumn> columns, out ApplicationTableFilter? hint)
    {
        hint = null;
        var text = part.AsSpan().Trim();
        var end = 0;
        if (text.IsEmpty || !(char.IsAsciiLetter(text[0]) || text[0] == '_'))
        {
            return false;
        }

        while (end < text.Length && IsWord(text[end]))
        {
            end++;
        }

        var column = FindColumn(text[..end], columns);
        var rest = text[end..].TrimStart();
        if (column < 0 || !TryOperator(ref rest, out var op) || !TryValue(rest.Trim(), columns[column].Type, out var value))
        {
            return false;
        }

        hint = new(column, op, value!);
        return true;
    }

    /// <summary>Finds a declared column by SQL identifier.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="columns">Declared columns.</param>
    /// <returns>Column ordinal or minus one.</returns>
    private static int FindColumn(ReadOnlySpan<char> name, IReadOnlyList<ApplicationTableColumn> columns)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (name.Equals(columns[i].Name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Reads a supported comparison operator.</summary>
    /// <param name="text">Remaining text, advanced past the operator.</param>
    /// <param name="op">Operator text.</param>
    /// <returns>Whether an operator was found.</returns>
    private static bool TryOperator(ref ReadOnlySpan<char> text, out string op)
    {
        op = string.Empty;
        if (text.IsEmpty || text[0] is not ('=' or '<' or '>' or '!'))
        {
            return false;
        }

        const int pairLength = 2;
        var length = IsOperatorPair(text) ? pairLength : 1;
        if (text[0] == '!' && length == 1)
        {
            return false;
        }

        op = text[..length].ToString();
        text = text[length..];
        return true;
    }

    /// <summary>Checks for a two-character comparison operator.</summary>
    /// <param name="text">Operator and remaining text.</param>
    /// <returns>Whether the leading characters form an operator pair.</returns>
    private static bool IsOperatorPair(ReadOnlySpan<char> text) =>
        text.Length > 1 && ((text[0], text[1]) is ('<', '=') or ('>', '=') or ('!', '=') or ('<', '>'));

    /// <summary>Reads a complete literal compatible with its declared column type.</summary>
    /// <param name="text">Literal text.</param>
    /// <param name="type">Column type.</param>
    /// <param name="value">Decoded value.</param>
    /// <returns>Whether the literal is supported.</returns>
    private static bool TryValue(ReadOnlySpan<char> text, Type type, out object? value)
    {
        value = null;
        if (type == typeof(string))
        {
            return TryString(text, out value);
        }

        if (type == typeof(int) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var small))
        {
            value = small;
            return true;
        }

        if (type == typeof(long) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var wide))
        {
            value = wide;
            return true;
        }

        return false;
    }

    /// <summary>Decodes one complete quoted SQL string.</summary>
    /// <param name="text">Literal text.</param>
    /// <param name="value">Decoded value.</param>
    /// <returns>Whether the literal is valid.</returns>
    private static bool TryString(ReadOnlySpan<char> text, out object? value)
    {
        value = null;
        if (text.Length < 2 || text[0] != '\'' || text[^1] != '\'')
        {
            return false;
        }

        var result = new StringBuilder();
        for (var i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '\'')
            {
                i++;
                if (i >= text.Length - 1 || text[i] != '\'')
                {
                    return false;
                }
            }

            _ = result.Append(text[i]);
        }

        value = result.ToString();
        return true;
    }
}
