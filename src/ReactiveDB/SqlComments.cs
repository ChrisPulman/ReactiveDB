// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Replaces SQL comments with whitespace.</summary>
internal static class SqlComments
{
    /// <summary>Preserves literals while removing nested comments.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>Normalized SQL.</returns>
    internal static string Normalize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return !HasPotentialComment(sql) ? sql : string.Create(sql.Length, sql, static (result, text) =>
        {
            text.AsSpan().CopyTo(result);
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] is '\'' or '"')
                {
                    i = Quoted(text, i);
                }
                else if (text.AsSpan(i).StartsWith("--", StringComparison.Ordinal))
                {
                    i = Line(result, i);
                }
                else if (text.AsSpan(i).StartsWith("/*", StringComparison.Ordinal))
                {
                    i = Block(result, text, i);
                }
            }
        });
    }

    /// <summary>Checks for a possible comment opener without parsing literals.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>Whether an opener may occur in the text.</returns>
    private static bool HasPotentialComment(string sql)
    {
        var span = sql.AsSpan();
        var i = span.IndexOfAny('-', '/');
        while (i >= 0 && i + 1 < span.Length)
        {
            span = span[i..];
            if (span[0] == '-' ? span[1] == '-' : span[1] == '*')
            {
                return true;
            }

            span = span[1..];
            i = span.IndexOfAny('-', '/');
        }

        return false;
    }

    /// <summary>Finds the end of quoted text.</summary>
    /// <param name="text">Original SQL text.</param>
    /// <param name="start">Opening delimiter position.</param>
    /// <returns>Last consumed position.</returns>
    private static int Quoted(string text, int start)
    {
        var quote = text[start];
        for (var i = start + 1; i < text.Length; i++)
        {
            if (text[i] != quote)
            {
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == quote)
            {
                i++;
                continue;
            }

            return i;
        }

        return text.Length;
    }

    /// <summary>Erases a line comment.</summary>
    /// <param name="result">Destination characters.</param>
    /// <param name="start">Opening delimiter position.</param>
    /// <returns>Last consumed position.</returns>
    private static int Line(Span<char> result, int start)
    {
        var i = start;
        while (i < result.Length && result[i] is not '\r' and not '\n')
        {
            result[i] = ' ';
            i++;
        }

        return i - 1;
    }

    /// <summary>Erases a nested block comment.</summary>
    /// <param name="result">Destination characters.</param>
    /// <param name="text">Original SQL text.</param>
    /// <param name="start">Opening delimiter position.</param>
    /// <returns>Last consumed position.</returns>
    /// <exception cref="FormatException">Block is unclosed.</exception>
    private static int Block(Span<char> result, string text, int start)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            var tail = text.AsSpan(i);
            var opening = tail.StartsWith("/*", StringComparison.Ordinal);
            var closing = tail.StartsWith("*/", StringComparison.Ordinal);
            result[i] = text[i] is '\r' or '\n' ? text[i] : ' ';
            if (!opening && !closing)
            {
                continue;
            }

            depth += opening ? 1 : -1;
            i++;
            result[i] = ' ';
            if (depth == 0)
            {
                return i;
            }
        }

        throw new FormatException("Unclosed SQL block comment.");
    }
}
