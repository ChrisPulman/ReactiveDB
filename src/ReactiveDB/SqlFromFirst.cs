// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Converts one FROM-first set operand to projection-first clause order.</summary>
internal static class SqlFromFirst
{
    /// <summary>Projection keyword.</summary>
    private const string Select = "SELECT";

    /// <summary>Source keyword.</summary>
    private const string From = "FROM";

    /// <summary>Clause boundaries, balanced groups and protected string literals.</summary>
    private static readonly Regex Tokens = new(
        @"'(?:[^']|'')*'|[();]|\b(?:SELECT|FROM|WHERE|GROUP\s+BY|HAVING|WINDOW|QUALIFY|ORDER\s+BY|USING\s+SAMPLE|LIMIT|OFFSET)\b",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Moves an explicit projection ahead of the source or supplies the wildcard.</summary>
    /// <param name="text">Left-trimmed query beginning with FROM.</param>
    /// <returns>Equivalent regular query.</returns>
    /// <exception cref="FormatException">A source or projection is missing or repeated.</exception>
    internal static string Expand(ReadOnlySpan<char> text)
    {
        if (text.Length == From.Length || !char.IsWhiteSpace(text[From.Length]))
        {
            throw new FormatException("Expected a relation after FROM.");
        }

        var projection = -1;
        var end = text.Length;
        var body = text[From.Length..];
        var skip = 0;
        foreach (var match in Tokens.EnumerateMatches(body))
        {
            if (match.Index < skip || body[match.Index] == '\'')
            {
                continue;
            }

            if (body[match.Index] == '(')
            {
                skip = SqlNesting.Close(body, match.Index + 1) + 1;
                continue;
            }

            var word = body.Slice(match.Index, match.Length);
            if (word.Equals(From, StringComparison.OrdinalIgnoreCase))
            {
                ValidateComparison(body[..match.Index]);
                continue;
            }

            if (!word.Equals(Select, StringComparison.OrdinalIgnoreCase))
            {
                end = match.Index + From.Length;
                break;
            }

            if (projection >= 0)
            {
                throw new FormatException("Unexpected second SELECT clause.");
            }

            projection = match.Index + From.Length;
        }

        return Project(text, projection, end);
    }

    /// <summary>Distinguishes a null-safe comparison from a repeated source.</summary>
    /// <param name="prefix">Text preceding a second FROM token.</param>
    /// <exception cref="FormatException">Repeated source clause.</exception>
    private static void ValidateComparison(ReadOnlySpan<char> prefix)
    {
        if (!SqlGrammar.IsDistinctPrefix(prefix))
        {
            throw new FormatException("Unexpected second FROM clause.");
        }
    }

    /// <summary>Appends the original suffix without changing its ordering.</summary>
    /// <param name="text">Complete operand.</param>
    /// <param name="projection">Projection offset or minus one.</param>
    /// <param name="end">First trailing clause or end of text.</param>
    /// <returns>Normalized operand.</returns>
    /// <exception cref="FormatException">Empty source or select list.</exception>
    private static string Project(ReadOnlySpan<char> text, int projection, int end)
    {
        if (text[From.Length..(projection < 0 ? end : projection)].Trim().IsEmpty)
        {
            throw new FormatException("FROM requires a relation.");
        }

        if (projection < 0)
        {
            return string.Concat("SELECT * ", text);
        }

        if (text[(projection + Select.Length)..end].Trim().IsEmpty)
        {
            throw new FormatException("SELECT requires a projection.");
        }

        return string.Concat(text[projection..end].TrimEnd(), " ", text[..projection], text[end..]);
    }
}
