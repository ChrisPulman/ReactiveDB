// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Separates the input relation, unpivot mappings and enclosing SELECT.</summary>
/// <param name="Source">Relation following FROM.</param>
/// <param name="Items">Source expressions and optional labels.</param>
/// <param name="Name">Label column.</param>
/// <param name="Values">Value column names.</param>
/// <param name="IncludeNulls">Whether incomplete groups survive.</param>
/// <param name="Projection">Optional surrounding SELECT.</param>
/// <param name="Tail">Remaining clauses.</param>
internal sealed record SqlUnpivotSyntax(string Source, string Items, string Name, string[] Values, bool IncludeNulls, string Projection, string Tail)
{
    /// <summary>Top-level keywords and protected regions.</summary>
    private static readonly Regex Tokens = new(
        @"'(?:[^']|'')*'|[()]|\b(?:UNPIVOT|FROM|ON|INTO)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Output names of the simplified form.</summary>
    private static readonly Regex Destination = new(
        @"\A\s*NAME\s+(?<name>\w+)\s+VALUE\s+(?<values>\w+(?:\s*,\s*\w+)*)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>SQL standard output names and the input list.</summary>
    private static readonly Regex Standard = new(
        @"\A\s*(?<keep>INCLUDE\s+NULLS\s*)?\(\s*(?:\(\s*(?<values>\w+(?:\s*,\s*\w+)*)\s*\)|(?<values>\w+))\s+FOR\s+(?<name>\w+)\s+IN\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Locates a reshape without consuming an inner query's clauses.</summary>
    /// <param name="text">Statement after any common table expressions.</param>
    /// <returns>The reshape or null for an ordinary query.</returns>
    internal static SqlUnpivotSyntax? Parse(string text)
    {
        const string keyword = "UNPIVOT";
        if (!text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var start = Find(text, keyword);
        if (start < 0)
        {
            return null;
        }

        var body = text[(start + keyword.Length)..].Trim().TrimEnd(';').TrimEnd();
        if (start == 0)
        {
            return Simplified(body);
        }

        // The same spelling may be a column or a relation name.
        return body.StartsWith('(') || body.StartsWith("INCLUDE", StringComparison.OrdinalIgnoreCase) ? From(text[..start], body) : null;
    }

    /// <summary>Looks for a keyword outside strings and parenthesized expressions.</summary>
    /// <param name="text">SQL fragment.</param>
    /// <param name="keyword">Clause name.</param>
    /// <returns>Token position or minus one.</returns>
    private static int Find(string text, string keyword)
    {
        var depth = 0;
        foreach (var match in Tokens.EnumerateMatches(text))
        {
            switch (text[match.Index])
            {
                case '(':
                {
                    depth++;
                    break;
                }

                case ')':
                {
                    depth--;
                    break;
                }

                default:
                {
                    if (depth == 0 && text.AsSpan(match.Index, match.Length).Equals(keyword, StringComparison.OrdinalIgnoreCase))
                    {
                        return match.Index;
                    }

                    break;
                }
            }
        }

        return -1;
    }

    /// <summary>Parses the standalone form.</summary>
    /// <param name="body">Text following UNPIVOT.</param>
    /// <returns>Unpivot inputs.</returns>
    /// <exception cref="FormatException">Missing source or malformed destination.</exception>
    private static SqlUnpivotSyntax Simplified(string body)
    {
        var on = Find(body, "ON");
        if (on <= 0)
        {
            throw new FormatException("UNPIVOT requires a source and ON list.");
        }

        var source = body[..on].TrimEnd();
        var items = body[(on + "ON".Length)..].TrimStart();
        var into = Find(items, "INTO");
        if (into < 0)
        {
            return new(source, items, "name", ["value"], false, string.Empty, string.Empty);
        }

        var destination = Destination.Match(items[(into + "INTO".Length)..]);
        if (!destination.Success)
        {
            throw new FormatException("Expected INTO NAME column VALUE columns.");
        }

        return new(source, items[..into].TrimEnd(), destination.Groups["name"].Value, SqlGrammar.Split(destination.Groups["values"].Value), false, string.Empty, string.Empty);
    }

    /// <summary>Parses an UNPIVOT clause after a source.</summary>
    /// <param name="prefix">Projection and source.</param>
    /// <param name="body">Text following UNPIVOT.</param>
    /// <returns>Unpivot inputs.</returns>
    /// <exception cref="FormatException">Malformed clause.</exception>
    private static SqlUnpivotSyntax From(string prefix, string body)
    {
        var from = Find(prefix, "FROM");
        var header = Standard.Match(body);
        if (from < 0 || !header.Success)
        {
            throw new FormatException("Expected FROM source UNPIVOT (values FOR name IN (columns)).");
        }

        var close = SqlNesting.Close(body, header.Length);
        var tail = body[(close + 1)..].TrimStart();
        if (!tail.StartsWith(')'))
        {
            throw new FormatException("Missing closing UNPIVOT parenthesis.");
        }

        return new(
            prefix[(from + "FROM".Length)..].Trim(),
            body[header.Length..close],
            header.Groups["name"].Value,
            SqlGrammar.Split(header.Groups["values"].Value),
            header.Groups["keep"].Success,
            prefix[..from].TrimEnd(),
            tail[1..].TrimStart());
    }
}
