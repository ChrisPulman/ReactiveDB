// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Converts extended string delimiters before downstream SQL tokenization.</summary>
internal static partial class SqlComments
{
    /// <summary>Dollar tags are case sensitive and may be empty.</summary>
    private static readonly Regex Tag = new(@"\A\$(?:[A-Za-z_][A-Za-z_0-9]*)?\$", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Protects SQL inside extended literals while preserving ordinary text and comments.</summary>
    /// <param name="sql">Input SQL.</param>
    /// <returns>SQL containing canonical single-quoted strings.</returns>
    internal static string Expand(string sql) => sql.Contains('$') || sql.Contains("E'", StringComparison.Ordinal) || sql.Contains("e'", StringComparison.Ordinal) ? Rewrite(sql) : sql;

    /// <summary>Rewrites extended strings outside comments and quoted tokens.</summary>
    /// <param name="sql">Source statement.</param>
    /// <returns>Canonical statement.</returns>
    private static string Rewrite(string sql)
    {
        StringBuilder? result = null;
        var copied = 0;
        var previous = '\0';
        for (var i = 0; i < sql.Length; i++)
        {
            var token = sql[i];
            if (char.IsWhiteSpace(token))
            {
                continue;
            }

            var skip = CommentEnd(sql, i);
            if (skip >= 0)
            {
                i = skip;
                continue;
            }

            var width = Opening(sql, i, previous == '$');
            var current = LiteralKind(token, width);
            RejectAdjacent(previous, current);
            previous = current;
            if (width == 0)
            {
                i = token is '\'' or '"' ? Quoted(sql, i) : i;
                continue;
            }

            result ??= new(sql.Length);
            _ = result.Append(sql, copied, i - copied).Append('\'');
            i = current == '$' ? Dollar(sql, i, width, result) : Escaped(sql, i + width, result);
            _ = result.Append('\'');
            copied = i + 1;
        }

        return result is null ? sql : result.Append(sql.AsSpan(copied)).ToString();
    }

    /// <summary>Locates comments without decoding quotes inside them.</summary>
    /// <param name="sql">Input SQL.</param>
    /// <param name="index">First potential comment character.</param>
    /// <returns>Last comment character or a negative sentinel.</returns>
    private static int CommentEnd(string sql, int index)
    {
        var tail = sql.AsSpan(index);
        if (tail.StartsWith("--", StringComparison.Ordinal))
        {
            return Line(sql, index);
        }

        return tail.StartsWith("/*", StringComparison.Ordinal) ? Block(sql, index) : -1;
    }

    /// <summary>Measures the prefix at a token boundary.</summary>
    /// <param name="sql">Input SQL.</param>
    /// <param name="index">Token position.</param>
    /// <param name="afterDollar">Whether the preceding token was a dollar literal.</param>
    /// <returns>Opening delimiter length or zero.</returns>
    private static int Opening(string sql, int index, bool afterDollar)
    {
        if (sql[index] is not ('$' or 'E' or 'e') || (!afterDollar && index > 0 && Identifier(sql[index - 1])))
        {
            return 0;
        }

        var tail = sql.AsSpan(index);
        if (tail[0] != '$')
        {
            return tail.StartsWith("E'", StringComparison.OrdinalIgnoreCase) ? "E'".Length : 0;
        }

        var tags = Tag.EnumerateMatches(tail);
        return tags.MoveNext() ? tags.Current.Length : 0;
    }

    /// <summary>Checks for an identifier continuation.</summary>
    /// <param name="value">Preceding character.</param>
    /// <returns>Whether the character belongs to an identifier.</returns>
    private static bool Identifier(char value) => value is '_' or '$' || char.IsLetterOrDigit(value);

    /// <summary>Identifies literal delimiters for concatenation checks.</summary>
    /// <param name="token">Initial character.</param>
    /// <param name="width">Extended delimiter width.</param>
    /// <returns>String delimiter or zero.</returns>
    private static char LiteralKind(char token, int width) => (token, width) switch
    {
        ('\'', _) => '\'',
        (_, 0) => '\0',
        ('$', _) => '$',
        _ => '\'',
    };

    /// <summary>Requires explicit concatenation with dollar strings.</summary>
    /// <param name="previous">Prior delimiter.</param>
    /// <param name="current">Current delimiter.</param>
    /// <exception cref="FormatException">Adjacent strings.</exception>
    private static void RejectAdjacent(char previous, char current)
    {
        if (previous != '\0' && current != '\0' && (previous == '$' || current == '$'))
        {
            throw new FormatException("Dollar strings require an explicit concatenation operator.");
        }
    }

    /// <summary>Copies a tagged body without interpreting its contents.</summary>
    /// <param name="sql">Input SQL.</param>
    /// <param name="index">Start of delimiter.</param>
    /// <param name="width">Delimiter length.</param>
    /// <param name="output">Canonical SQL.</param>
    /// <returns>Last character of the closing delimiter.</returns>
    /// <exception cref="FormatException">Unterminated dollar string.</exception>
    private static int Dollar(string sql, int index, int width, StringBuilder output)
    {
        var body = sql.AsSpan(index + width);
        var length = body.IndexOf(sql.AsSpan(index, width), StringComparison.Ordinal);
        if (length < 0)
        {
            throw new FormatException("Unterminated dollar-quoted string.");
        }

        var start = output.Length;
        _ = output.Append(body[..length]).Replace("'", "''", start, length);
        return index + width + length + width - 1;
    }
}
