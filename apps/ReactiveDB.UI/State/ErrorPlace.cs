// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Finds the place of a mistake in a script.</summary>
internal static class ErrorPlace
{
    /// <summary>Longest text searched as one piece. Servers quote the rest of a statement after the mistake.</summary>
    private const int MaximumLength = 80;

    /// <summary>Finds a mistake.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="name">Name or text in the message, or an empty string.</param>
    /// <param name="facts">Position given by the source.</param>
    /// <returns>Zero-based position and length, or -1 when the place is not known.</returns>
    internal static (int Position, int Length) Find(string sql, string name, in ErrorFacts facts)
    {
        // Sources count from the statement that they received, which can be a part of the script, so a position counts only when it fits the name.
        var word = name.Length > MaximumLength ? name[..MaximumLength] : name;
        var position = facts.Position - 1;
        if ((uint)position < (uint)sql.Length && (word.Length == 0 || Matches(sql, position, word)))
        {
            return (position, WordLength(sql, position));
        }

        var start = LineStart(sql, facts.Line);
        if (word.Length != 0)
        {
            return FindName(sql, word, start);
        }

        return facts.Line > 0 && start < sql.Length ? (start, LineLength(sql, start)) : (-1, 0);
    }

    /// <summary>Finds a name, first with and then without the table before it.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="word">Name.</param>
    /// <param name="start">Position where the search starts, although the whole script is searched when it finds nothing.</param>
    /// <returns>Position and length, or -1.</returns>
    private static (int Position, int Length) FindName(string sql, string word, int start)
    {
        var found = Search(sql, word, start);
        if (found < 0 && start > 0)
        {
            found = Search(sql, word, 0);
        }

        if (found >= 0)
        {
            return (found, word.Length);
        }

        var dot = word.LastIndexOf('.');
        return dot < 0 ? (-1, 0) : FindName(sql, word[(dot + 1)..], start);
    }

    /// <summary>Compares the name with the text at a position, which can start with a table name or quote.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="position">Position given by the source.</param>
    /// <param name="word">Name.</param>
    /// <returns>Whether the position belongs to the name.</returns>
    private static bool Matches(string sql, int position, string word)
    {
        var area = sql.AsSpan(position, Math.Min(sql.Length - position, WordLength(sql, position) + word.Length));
        return area.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Finds a whole word outside comments and text values.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="word">Word.</param>
    /// <param name="from">First position.</param>
    /// <returns>Position, or -1.</returns>
    private static int Search(string sql, string word, int from)
    {
        for (var index = 0; index < sql.Length;)
        {
            if (index >= from && IsWord(sql, index, word))
            {
                return index;
            }

            index = Next(sql, index);
        }

        return -1;
    }

    /// <summary>Advances to the next character, or behind a comment or text value.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Next position.</returns>
    private static int Next(string sql, int index)
    {
        var rest = sql.AsSpan(index);
        var end = rest switch
        {
            ['\'', ..] => After(rest, "'"),
            ['-', '-', ..] => After(rest, "\n"),
            ['/', '*', ..] => After(rest, "*/"),
            _ => 1,
        };
        return index + end;
    }

    /// <summary>Finds the end of a comment or text value.</summary>
    /// <param name="text">Text from its start.</param>
    /// <param name="end">Closing characters.</param>
    /// <returns>Number of characters.</returns>
    private static int After(ReadOnlySpan<char> text, string end)
    {
        var found = text[1..].IndexOf(end, StringComparison.Ordinal);
        return found < 0 ? text.Length : found + 1 + end.Length;
    }

    /// <summary>Checks a whole word.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="index">Position.</param>
    /// <param name="word">Word.</param>
    /// <returns>Whether the word starts and ends here.</returns>
    private static bool IsWord(string sql, int index, string word) =>
        sql.AsSpan(index).StartsWith(word, StringComparison.OrdinalIgnoreCase)
        && !(IsLetter(sql, index - 1) && IsLetter(sql, index))
        && !(IsLetter(sql, index + word.Length - 1) && IsLetter(sql, index + word.Length));

    /// <summary>Checks a character of a name.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="index">Position, which can be outside the script.</param>
    /// <returns>Whether it belongs to a name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsLetter(string sql, int index) => (uint)index < (uint)sql.Length && (char.IsLetterOrDigit(sql[index]) || sql[index] == '_');

    /// <summary>Measures the word or quoted text at a position.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="position">Position.</param>
    /// <returns>Its length, at least one.</returns>
    private static int WordLength(string sql, int position)
    {
        if (sql[position] is '\'' or '"')
        {
            var close = sql.IndexOf(sql[position], position + 1);
            return close < 0 ? 1 : close - position + 1;
        }

        var end = position;
        while (IsLetter(sql, end))
        {
            end++;
        }

        return Math.Max(1, end - position);
    }

    /// <summary>Finds the start of a line.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="line">One-based line.</param>
    /// <returns>Its first character, or the end of the script.</returns>
    private static int LineStart(string sql, int line)
    {
        var start = 0;
        for (var current = 1; current < line; current++)
        {
            var end = sql.IndexOf('\n', start);
            if (end < 0)
            {
                return sql.Length;
            }

            start = end + 1;
        }

        return start;
    }

    /// <summary>Measures a line.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="start">First character.</param>
    /// <returns>Characters without the line break.</returns>
    private static int LineLength(string sql, int start)
    {
        var line = sql.AsSpan(start);
        var end = line.IndexOfAny('\r', '\n');
        return end < 0 ? line.Length : end;
    }
}
