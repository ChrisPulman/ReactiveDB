// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Boundaries of a PIVOT statement or FROM clause.</summary>
/// <param name="Source">Input relation.</param>
/// <param name="Axes">Expressions with optional IN lists.</param>
/// <param name="Measures">Aggregate expressions.</param>
/// <param name="Groups">Explicit row keys, or null for inferred keys.</param>
/// <param name="Projection">Enclosing SELECT.</param>
/// <param name="Tail">Clauses following the pivot.</param>
internal sealed record SqlPivotSyntax(string Source, string[] Axes, string[] Measures, string[]? Groups, string Projection, string Tail)
{
    /// <summary>Pivot statement keyword.</summary>
    private const string Keyword = "PIVOT";

    /// <summary>Recognizes a top-level pivot.</summary>
    /// <param name="text">Query text.</param>
    /// <returns>Parsed reshape or null.</returns>
    internal static SqlPivotSyntax? Parse(string text)
    {
        if (!text.Contains(Keyword, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        text = text.TrimEnd().TrimEnd(';').TrimEnd();
        if (SqlGrammar.FindClause(text, "PIVOT_WIDER") == 0)
        {
            return Simple(text["PIVOT_WIDER".Length..].TrimStart());
        }

        var index = SqlGrammar.FindClause(text, Keyword);
        if (index < 0)
        {
            return null;
        }

        var rest = text[(index + Keyword.Length)..].TrimStart();
        if (index == 0)
        {
            return Simple(rest);
        }

        return rest.StartsWith('(') ? Standard(text[..index], rest) : null;
    }

    /// <summary>Reads a simplified statement from the trailing clauses inward.</summary>
    /// <param name="text">Text after PIVOT.</param>
    /// <returns>Pivot definition.</returns>
    /// <exception cref="FormatException">Missing pivot clauses.</exception>
    private static SqlPivotSyntax Simple(string text)
    {
        var end = text.Length;
        foreach (var keyword in new[] { "ORDER", "LIMIT", "OFFSET" })
        {
            var start = SqlGrammar.FindClause(text, keyword);
            if (start >= 0)
            {
                end = Math.Min(start, end);
            }
        }

        var tail = text[end..];
        text = text[..end].TrimEnd();
        var group = ReadGroups(ref text);
        var measures = Take(ref text, "USING");
        var axes = Take(ref text, "ON");
        if (axes is null && measures is null && group is null)
        {
            throw new FormatException("PIVOT requires ON, USING or GROUP BY.");
        }

        return new(text, axes is null ? [] : SqlGrammar.Split(axes), measures is null ? ["COUNT(*)"] : SqlGrammar.Split(measures), group, string.Empty, tail);
    }

    /// <summary>Reads an aggregate list and FOR clause from a standard pivot.</summary>
    /// <param name="prefix">Text before PIVOT.</param>
    /// <param name="text">Pivot specification with parentheses.</param>
    /// <returns>Pivot definition.</returns>
    /// <exception cref="FormatException">Missing FROM or FOR.</exception>
    private static SqlPivotSyntax Standard(string prefix, string text)
    {
        var from = SqlGrammar.FindClause(prefix, "FROM");
        var close = SqlNesting.Close(text, 1);
        var body = text[1..close].Trim();
        var groups = ReadGroups(ref body);
        var axes = Take(ref body, "FOR");
        if (from < 0 || axes is null)
        {
            throw new FormatException("Expected FROM source PIVOT (aggregate FOR axis IN (values)).");
        }

        return new(prefix[(from + "FROM".Length)..].Trim(), StandardAxes(axes), SqlGrammar.Split(body), groups, prefix[..from].TrimEnd(), text[(close + 1)..].Trim());
    }

    /// <summary>Separates consecutive IN lists in standard syntax.</summary>
    /// <param name="axes">Text after FOR.</param>
    /// <returns>Axis expressions.</returns>
    /// <exception cref="FormatException">Missing value list.</exception>
    private static string[] StandardAxes(string axes)
    {
        var result = new List<string>();
        do
        {
            var start = SqlGrammar.FindClause(axes, "IN");
            if (start < 0)
            {
                throw new FormatException("Expected an IN list for each pivot axis.");
            }

            var open = axes.IndexOf('(', start);
            if (open < 0)
            {
                throw new FormatException("Expected a parenthesized pivot value list.");
            }

            var end = SqlNesting.Close(axes, open + 1) + 1;
            result.Add(axes[..end]);
            axes = axes[end..].TrimStart().TrimStart(',').TrimStart();
        }
        while (axes.Length != 0);

        return [.. result];
    }

    /// <summary>Extracts an explicit grouping clause.</summary>
    /// <param name="text">Remaining query.</param>
    /// <returns>Row keys or null.</returns>
    /// <exception cref="FormatException">Invalid grouping clause.</exception>
    private static string[]? ReadGroups(ref string text)
    {
        var group = Take(ref text, "GROUP");
        if (group is null)
        {
            return null;
        }

        const string by = "BY";
        if (group.Length <= by.Length || !group.StartsWith(by, StringComparison.OrdinalIgnoreCase) || !char.IsWhiteSpace(group[by.Length]))
        {
            throw new FormatException("Expected GROUP BY columns.");
        }

        return SqlGrammar.Split(group[by.Length..]);
    }

    /// <summary>Removes a trailing top-level clause if present.</summary>
    /// <param name="text">Remaining input.</param>
    /// <param name="keyword">Clause keyword.</param>
    /// <returns>Trimmed body.</returns>
    private static string? Take(ref string text, string keyword)
    {
        var start = SqlGrammar.FindClause(text, keyword);
        if (start < 0)
        {
            return null;
        }

        var value = text[(start + keyword.Length)..].Trim();
        text = text[..start].TrimEnd();
        return value;
    }
}
