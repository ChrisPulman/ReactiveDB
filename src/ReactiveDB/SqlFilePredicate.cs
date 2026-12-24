// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Conservatively adapts a bound file query for Parquet row-group pruning.</summary>
internal static class SqlFilePredicate
{
    /// <summary>Recognizes a single simple projection and source followed by a predicate.</summary>
    private static readonly Regex Query = new(
        @"\ASELECT\s+(?:\*|COUNT\(\*\)(?:\s+AS\s+[A-Za-z_][A-Za-z_0-9]*)?|[A-Za-z_][A-Za-z_0-9]*(?:\s*,\s*[A-Za-z_][A-Za-z_0-9]*)*)\s+FROM\s+(?<source>[A-Za-z_][A-Za-z_0-9]*)(?:\s+(?:AS\s+)?(?<alias>[A-Za-z_][A-Za-z_0-9]*))?\s+WHERE\s+(?<predicate>[\s\S]+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Separates quoted text from words and statement separators.</summary>
    private static readonly Regex Tokens = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|`(?:[^`]|``)*`|\\[(?:[^\\]]|\\]\\])*\\]|[A-Za-z_][A-Za-z_0-9]*|;",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Keywords that identify unsupported nested or compound statements.</summary>
    private static readonly FrozenSet<string> Unsupported = new[]
    {
        "SELECT", "FROM", "JOIN", "UNION", "INTERSECT", "EXCEPT", "WITH", "GROUP", "HAVING", "LIMIT", "OFFSET", "WINDOW", "QUALIFY",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Replaces the private source and optional alias in a supported query.</summary>
    /// <param name="statement">File query after source binding.</param>
    /// <param name="name">The private file source name.</param>
    /// <returns>The pruning query, or an empty string when its shape is unsupported.</returns>
    internal static string Normalize(string statement, string name)
    {
        var match = Query.Match(statement);
        if (!match.Success || !match.Groups["source"].ValueSpan.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var predicate = match.Groups["predicate"].ValueSpan;
        var keywords = Unsupported.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (var token in Tokens.EnumerateMatches(predicate))
        {
            var text = predicate.Slice(token.Index, token.Length);
            if (text.SequenceEqual(";") || keywords.Contains(text))
            {
                return string.Empty;
            }
        }

        var source = match.Groups["source"];
        var alias = match.Groups["alias"];
        var end = alias.Success ? alias.Index + alias.Length : source.Index + source.Length;
        return string.Concat(statement.AsSpan(0, source.Index), "input", statement.AsSpan(end));
    }
}
