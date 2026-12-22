// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Matches whole Unicode strings using shell wildcard syntax.</summary>
internal static class SqlGlob
{
    /// <summary>Matches with bounded memory and retries only the latest star.</summary>
    /// <param name="text">Input string.</param>
    /// <param name="pattern">Wildcard pattern.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Whether the complete input matches.</returns>
    internal static bool Match(string text, string pattern, CancellationToken token = default)
    {
        var input = 0;
        var position = 0;
        var retry = -1;
        var consumed = 0;
        while (input < text.Length)
        {
            token.ThrowIfCancellationRequested();
            if (position < pattern.Length && pattern[position] == '*')
            {
                position++;
                retry = position;
                consumed = input;
                continue;
            }

            var next = position;
            var actual = Read(text, input, out var width);
            if (Token(pattern, ref next, actual))
            {
                input += width;
                position = next;
                continue;
            }

            if (retry < 0)
            {
                return false;
            }

            _ = Read(text, consumed, out width);
            consumed += width;
            input = consumed;
            position = retry;
        }

        while (position < pattern.Length && pattern[position] == '*')
        {
            position++;
        }

        return position == pattern.Length;
    }

    /// <summary>Matches one pattern token, preserving the retry cursor on failure.</summary>
    /// <param name="pattern">Pattern text.</param>
    /// <param name="position">Pattern cursor.</param>
    /// <param name="actual">Input code point.</param>
    /// <returns>Whether the token matches.</returns>
    private static bool Token(string pattern, ref int position, int actual)
    {
        if (position == pattern.Length)
        {
            return false;
        }

        var expected = Read(pattern, position, out var width);
        position += width;
        switch (expected)
        {
            case '?':
                return true;
            case '[':
                return Class(pattern, ref position, actual);
            case '\\':
            {
                if (position == pattern.Length)
                {
                    return false;
                }

                expected = Read(pattern, position, out width);
                position += width;
                break;
            }
        }

        return actual == expected;
    }

    /// <summary>Matches a bracket set, including negation, ranges and a leading closing bracket.</summary>
    /// <param name="pattern">Pattern text.</param>
    /// <param name="position">Cursor following the opening bracket.</param>
    /// <param name="actual">Input code point.</param>
    /// <returns>Whether a complete class matches.</returns>
    private static bool Class(string pattern, ref int position, int actual)
    {
        var negate = position < pattern.Length && pattern[position] == '!';
        position += negate ? 1 : 0;
        var start = position;
        var found = false;
        while (position < pattern.Length)
        {
            var first = Read(pattern, position, out var width);
            if (first == ']' && position > start)
            {
                position++;
                return found != negate;
            }

            position += width;
            var last = RangeEnd(pattern, ref position, first);
            found |= actual >= first && actual <= last;
        }

        return false;
    }

    /// <summary>Reads an optional inclusive range endpoint.</summary>
    /// <param name="pattern">Pattern text.</param>
    /// <param name="position">Cursor following the first member.</param>
    /// <param name="first">Default endpoint.</param>
    /// <returns>The range endpoint.</returns>
    private static int RangeEnd(string pattern, ref int position, int first)
    {
        if (position + 1 >= pattern.Length || pattern[position] != '-' || pattern[position + 1] == ']')
        {
            return first;
        }

        var last = Read(pattern, position + 1, out var width);
        position += width + 1;
        return last;
    }

    /// <summary>Reads one Unicode scalar without allocating substrings.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="position">UTF-16 offset.</param>
    /// <param name="width">UTF-16 width.</param>
    /// <returns>The Unicode scalar value.</returns>
    private static int Read(string text, int position, out int width)
    {
        var rune = Rune.GetRuneAt(text, position);
        width = rune.Utf16SequenceLength;
        return rune.Value;
    }
}
