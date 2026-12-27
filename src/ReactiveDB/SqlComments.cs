// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Replaces SQL comments with whitespace.</summary>
internal static partial class SqlComments
{
    /// <summary>Preserves literals while removing nested comments and the line breaks after the text, because .NET 10 loses the groups of a match that ends with a line break.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>Normalized SQL.</returns>
    internal static string Normalize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return Blank(sql.TrimEnd('\n'));
    }

    /// <summary>Preserves literals and the line breaks after the text while removing nested comments, so that CURRENT_QUERY() returns the end of a write.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>SQL without comments.</returns>
    internal static string Blank(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        sql = Expand(sql);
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
                    var end = Line(text, i);
                    result[i..(end + 1)].Fill(' ');
                    i = end;
                }
                else if (text.AsSpan(i).StartsWith("/*", StringComparison.Ordinal))
                {
                    var end = Block(text, i);
                    Clear(result[i..(end + 1)]);
                    i = end;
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

    /// <summary>Clears a block while preserving line numbers.</summary>
    /// <param name="text">Comment characters.</param>
    private static void Clear(Span<char> text)
    {
        foreach (ref var value in text)
        {
            value = value is '\r' or '\n' ? value : ' ';
        }
    }

    /// <summary>Finds the last character of a line comment.</summary>
    /// <param name="text">Original SQL.</param>
    /// <param name="start">Opening delimiter position.</param>
    /// <returns>Last consumed position.</returns>
    private static int Line(string text, int start)
    {
        var newline = text.AsSpan(start).IndexOfAny('\r', '\n');
        return (newline < 0 ? text.Length : start + newline) - 1;
    }

    /// <summary>Finds the end of a nested block comment.</summary>
    /// <param name="text">Original SQL text.</param>
    /// <param name="start">Opening delimiter position.</param>
    /// <returns>Last consumed position.</returns>
    /// <exception cref="FormatException">Block is unclosed.</exception>
    private static int Block(string text, int start)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            var tail = text.AsSpan(i);
            var opening = tail.StartsWith("/*", StringComparison.Ordinal);
            var closing = tail.StartsWith("*/", StringComparison.Ordinal);
            if (!opening && !closing)
            {
                continue;
            }

            depth += opening ? 1 : -1;
            i++;
            if (depth == 0)
            {
                return i;
            }
        }

        throw SqlDiagnostic.Error(text, start, "/*".Length, SqlDiagnosticCategory.Lexical, "SQL_LEX_LITERAL", "Unclosed SQL block comment.");
    }
}
