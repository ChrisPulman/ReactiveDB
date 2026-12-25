// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A validated request for a statically registered extension.</summary>
/// <param name="Name">Registered extension name.</param>
/// <param name="Install">Whether installation was requested.</param>
/// <param name="Load">Whether loading was requested.</param>
/// <param name="Force">Whether installation was forced.</param>
internal sealed record SqlExtensionCommand(string Name, bool Install, bool Load, bool Force)
{
    /// <summary>Recognizes extension command prefixes.</summary>
    private static readonly Regex Probe = new(
        @"\A\s*(?:INSTALL|LOAD|FORCE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Standalone command grammar; comments are removed only outside quoted text.</summary>
    private static readonly Regex Grammar = new(
        """\A\s*(?:(?<force>FORCE)\s+)?(?:(?<install>INSTALL)(?:\s+AND\s+(?<load>LOAD))?|(?<load>LOAD))\s+(?<name>"(?:[^"]|"")*"|'(?:[^']|'')*'|[^\s;]+)(?<tail>[\s\S]*?)\s*;?\s*\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes a command without consuming unrelated SQL.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="command">Validated command when recognized.</param>
    /// <returns>Whether the statement is an extension command.</returns>
    /// <exception cref="ArgumentNullException">Input is null.</exception>
    /// <exception cref="FormatException">Syntax is malformed.</exception>
    /// <exception cref="NotSupportedException">Dynamic loading is unsupported.</exception>
    internal static bool TryParse(string sql, out SqlExtensionCommand? command)
    {
        ArgumentNullException.ThrowIfNull(sql);
        command = null;
        if (IsUnrelated(sql))
        {
            return false;
        }

        var text = RemoveComments(sql);
        if (!Probe.IsMatch(text))
        {
            return false;
        }

        var match = Grammar.Match(text.TrimEnd());
        if (!match.Success || (match.Groups["force"].Success && !match.Groups["install"].Success))
        {
            throw new FormatException("Malformed extension command.");
        }

        var name = match.Groups["name"].Value;
        if (name[0] is '"' or '\'')
        {
            const int quoteCount = 2;
            var quote = name[0];
            name = name[1..^1].Replace(new(quote, quoteCount), quote.ToString(), StringComparison.Ordinal);
        }

        if (!IsName(name))
        {
            throw new NotSupportedException("DynamicExtensionUnsupported: only registered extension identifiers are supported.");
        }

        var tail = match.Groups["tail"].Value.Trim();
        if (tail.Length != 0)
        {
            throw new NotSupportedException("DynamicExtensionUnsupported: repositories, versions and dynamic extension code are unsupported.");
        }

        command = new(name, match.Groups["install"].Success, match.Groups["load"].Success, match.Groups["force"].Success);
        return true;
    }

    /// <summary>Rejects ordinary leading SQL keywords without creating a trivia buffer.</summary>
    /// <param name="sql">Original statement.</param>
    /// <returns>Whether the prefix excludes extension syntax.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsUnrelated(string sql)
    {
        var leading = sql.AsSpan().TrimStart();
        return !leading.IsEmpty && char.IsAsciiLetter(leading[0]) && !Probe.IsMatch(sql);
    }

    /// <summary>Checks the static identifier alphabet.</summary>
    /// <param name="name">Decoded name.</param>
    /// <returns>Whether the name is safe.</returns>
    private static bool IsName(string name)
    {
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Strips comments outside quoted tokens.</summary>
    /// <param name="sql">Original text.</param>
    /// <returns>Text without comments.</returns>
    /// <exception cref="FormatException">Unterminated trivia or quote.</exception>
    private static string RemoveComments(string sql)
    {
        var result = new System.Text.StringBuilder();
        var position = 0;
        while (position < sql.Length)
        {
            var start = position;
            var c = sql[position];
            position++;
            if (c is '"' or '\'')
            {
                position = QuoteEnd(sql, position, c);
                _ = result.Append(sql[start..position]);
            }
            else if (sql.AsSpan(start).StartsWith("--", StringComparison.Ordinal))
            {
                while (position < sql.Length && sql[position] is not '\r' and not '\n')
                {
                    position++;
                }

                _ = result.Append(' ');
            }
            else if (sql.AsSpan(start).StartsWith("/*", StringComparison.Ordinal))
            {
                position = CommentEnd(sql, position + 1);
                _ = result.Append(' ');
            }
            else
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>Reads a quoted SQL token.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="position">Position after opening quote.</param>
    /// <param name="quote">Delimiter.</param>
    /// <returns>Position after closing quote.</returns>
    /// <exception cref="FormatException">Quote is unterminated.</exception>
    private static int QuoteEnd(string sql, int position, char quote)
    {
        while (position < sql.Length)
        {
            var c = sql[position];
            position++;
            if (c != quote)
            {
                continue;
            }

            if (position == sql.Length || sql[position] != quote)
            {
                return position;
            }

            position++;
        }

        throw new FormatException("Unterminated SQL quote.");
    }

    /// <summary>Reads nested block trivia.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="position">Position after opening delimiter.</param>
    /// <returns>Position after closing delimiter.</returns>
    /// <exception cref="FormatException">Comment is unterminated.</exception>
    private static int CommentEnd(string sql, int position)
    {
        const int delimiterLength = 2;
        var depth = 1;
        while (position < sql.Length)
        {
            var remaining = sql.AsSpan(position);
            if (remaining.StartsWith("/*", StringComparison.Ordinal))
            {
                depth++;
                position += delimiterLength;
            }
            else if (remaining.StartsWith("*/", StringComparison.Ordinal))
            {
                depth--;
                position += delimiterLength;
                if (depth == 0)
                {
                    return position;
                }
            }
            else
            {
                position++;
            }
        }

        throw new FormatException("Unterminated SQL comment.");
    }
}
