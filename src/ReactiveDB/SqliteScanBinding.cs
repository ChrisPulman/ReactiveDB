// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds caller-owned SQLite snapshot sources without accessing files.</summary>
internal static class SqliteScanBinding
{
    /// <summary>Closing token offset in a scan call.</summary>
    private const int CallClose = 5;

    /// <summary>Table literal token offset.</summary>
    private const int TableOffset = 4;

    /// <summary>Separates SQL words, quoted values, and punctuation.</summary>
    private static readonly Regex Tokens = new(
        "'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"|`(?:``|[^`])*`|\\[[^\\]]*\\]|\\w+|[^\\s]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Binds physical scan sources to the supplied snapshot.</summary>
    /// <param name="sql">The query text.</param>
    /// <returns>Bound query text and the single requested table.</returns>
    /// <exception cref="FormatException">A physical source or scan call is invalid.</exception>
    internal static (string Sql, string Table) Bind(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var normalized = SqlComments.Normalize(sql);
        var tokens = Tokens.Matches(normalized);
        var sources = SqlStreamScope.Sources(normalized, tokens);
        var bound = new StringBuilder(normalized.Length);
        var copied = 0;
        string? table = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (!tokens[index].Value.Equals("sqlite_scan", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = ReadCall(tokens, index, sources);
            if (table is not null && !table.Equals(name, StringComparison.Ordinal))
            {
                throw new FormatException("A SQLite snapshot query cannot mix tables.");
            }

            table = name;
            var start = tokens[index];
            var close = tokens[index + CallClose];
            _ = bound.Append(normalized, copied, start.Index - copied).Append("input");
            copied = close.Index + close.Length;
            index += CallClose;
        }

        if (sources.Count != 0 || table is null)
        {
            throw new FormatException("Expected a SQLite scan over the input snapshot.");
        }

        return (bound.Append(normalized, copied, normalized.Length - copied).ToString(), table);
    }

    /// <summary>Validates one scan and extracts the requested table.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Scan function position.</param>
    /// <param name="sources">Unbound source offsets.</param>
    /// <returns>Decoded table name.</returns>
    /// <exception cref="FormatException">Invalid call shape or table literal.</exception>
    private static string ReadCall(MatchCollection tokens, int index, HashSet<int> sources)
    {
        const int inputOffset = 2;
        const int separator = 3;
        const int minimumLength = 3;
        if (!sources.Remove(tokens[index].Index) || index + CallClose >= tokens.Count
            || tokens[index + 1].Value != "("
            || !tokens[index + inputOffset].Value.Equals("'input'", StringComparison.OrdinalIgnoreCase)
            || tokens[index + separator].Value != ","
            || tokens[index + CallClose].Value != ")")
        {
            throw new FormatException("Expected sqlite_scan('input', 'table') as a query source.");
        }

        var literal = tokens[index + TableOffset].Value;
        if (literal.Length < minimumLength || literal[0] != '\'')
        {
            throw new FormatException("The SQLite table must be a nonempty string literal.");
        }

        return literal[1..^1].Replace("''", "'", StringComparison.Ordinal);
    }
}
