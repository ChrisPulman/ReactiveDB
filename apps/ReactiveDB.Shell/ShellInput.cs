// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Shell;

/// <summary>SQL framing and separately quoted dot-command arguments.</summary>
public static class ShellInput
{
    /// <summary>Length of either comment opening delimiter.</summary>
    private const int CommentDelimiterLength = 2;

    /// <summary>Recognizes whitespace and complete comments without treating unfinished comments as empty input.</summary>
    /// <param name="sql">Buffered input.</param>
    /// <returns>Whether no SQL token is present.</returns>
    public static bool IsTrivia(string sql)
    {
        for (var index = 0; index < sql.Length; index++)
        {
            if (char.IsWhiteSpace(sql[index]))
            {
                continue;
            }

            var start = index;
            if (!TrySkipComment(sql, ref index))
            {
                return false;
            }

            if (index >= sql.Length && sql.AsSpan(start).StartsWith("/*", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Splits one dot-command line; quotes double themselves and backslashes remain literal.</summary>
    /// <param name="line">Complete command line.</param>
    /// <returns>Decoded arguments.</returns>
    /// <exception cref="FormatException">A quoted argument is not terminated.</exception>
    public static IReadOnlyList<string> Tokenize(string line)
    {
        var result = new List<string>();
        var value = new StringBuilder();
        var started = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c is '\'' or '"')
            {
                i = AppendQuotedArgument(line, i, value);
                started = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (started)
                {
                    result.Add(value.ToString());
                    _ = value.Clear();
                    started = false;
                }
            }
            else
            {
                _ = value.Append(c);
                started = true;
            }
        }

        if (started)
        {
            result.Add(value.ToString());
        }

        return result;
    }

    /// <summary>Finds the last complete statement boundary outside quotes and nested comments.</summary>
    /// <param name="sql">Buffered SQL.</param>
    /// <returns>Offset following the last statement terminator, or zero.</returns>
    public static int CompleteLength(string sql)
    {
        var boundary = 0;
        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (c is '\'' or '"')
            {
                i = SkipQuotedSql(sql, i);
            }
            else if (TrySkipComment(sql, ref i))
            {
                continue;
            }
            else if (c == '$')
            {
                i = SkipDollarSql(sql, i);
            }
            else if (c == ';')
            {
                boundary = i + 1;
            }
        }

        return boundary;
    }

    /// <summary>Appends a quoted command argument and returns its closing quote index.</summary>
    /// <param name="line">Command line.</param>
    /// <param name="start">Opening quote index.</param>
    /// <param name="value">Argument being constructed.</param>
    /// <returns>Closing quote index.</returns>
    /// <exception cref="FormatException">The quoted argument is not terminated.</exception>
    private static int AppendQuotedArgument(string line, int start, StringBuilder value)
    {
        var quote = line[start];
        for (var i = start + 1; i < line.Length; i++)
        {
            if (line[i] != quote)
            {
                _ = value.Append(line[i]);
            }
            else if (i + 1 < line.Length && line[i + 1] == quote)
            {
                _ = value.Append(quote);
                i++;
            }
            else
            {
                return i;
            }
        }

        throw new FormatException("Unterminated dot-command quote.");
    }

    /// <summary>Skips a quoted SQL value or identifier.</summary>
    /// <param name="sql">Buffered SQL.</param>
    /// <param name="start">Opening quote index.</param>
    /// <returns>Closing quote index, or the input length if incomplete.</returns>
    private static int SkipQuotedSql(string sql, int start)
    {
        var quote = sql[start];
        for (var i = start + 1; i < sql.Length; i++)
        {
            if (sql[i] == quote)
            {
                if (i + 1 < sql.Length && sql[i + 1] == quote)
                {
                    i++;
                }
                else
                {
                    return i;
                }
            }
        }

        return sql.Length;
    }

    /// <summary>Skips a line or block comment at the current index.</summary>
    /// <param name="sql">Buffered SQL.</param>
    /// <param name="index">Current index, updated to the comment end.</param>
    /// <returns>Whether a comment was found.</returns>
    private static bool TrySkipComment(string sql, ref int index)
    {
        var next = index + 1 < sql.Length ? sql[index + 1] : '\0';
        if (sql[index] == '-' && next == '-')
        {
            var end = sql.IndexOf('\n', index + CommentDelimiterLength);
            index = end < 0 ? sql.Length : end;
            return true;
        }

        if (sql[index] == '/' && next == '*')
        {
            index = SkipBlockComment(sql, index);
            return true;
        }

        return false;
    }

    /// <summary>Skips a potentially nested block comment.</summary>
    /// <param name="sql">Buffered SQL.</param>
    /// <param name="start">Opening delimiter index.</param>
    /// <returns>Closing delimiter index, or the input length if incomplete.</returns>
    private static int SkipBlockComment(string sql, int start)
    {
        var depth = 1;
        for (var i = start + CommentDelimiterLength; i + 1 < sql.Length; i++)
        {
            if (sql[i] == '/' && sql[i + 1] == '*')
            {
                depth++;
                i++;
            }
            else if (sql[i] == '*' && sql[i + 1] == '/')
            {
                depth--;
                i++;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return sql.Length;
    }

    /// <summary>Skips a dollar-quoted SQL literal when a delimiter is present.</summary>
    /// <param name="sql">Buffered SQL.</param>
    /// <param name="start">Dollar sign index.</param>
    /// <returns>The closing delimiter index, input length if incomplete, or start if no delimiter is present.</returns>
    private static int SkipDollarSql(string sql, int start)
    {
        var end = start + 1;
        while (end < sql.Length && (char.IsLetterOrDigit(sql[end]) || sql[end] == '_'))
        {
            end++;
        }

        if (end >= sql.Length || sql[end] != '$')
        {
            return start;
        }

        var delimiter = sql[start..(end + 1)];
        var close = sql.IndexOf(delimiter, end + 1, StringComparison.Ordinal);
        return close < 0 ? sql.Length : close + delimiter.Length - 1;
    }
}
