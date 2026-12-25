// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Finds the columns of a condition that an index can answer.</summary>
internal static class PlanColumns
{
    /// <summary>Largest number of columns of a suggested index.</summary>
    private const int Most = 3;

    /// <summary>Number of tokens in front of the type of a conversion.</summary>
    private const int CastLength = 2;

    /// <summary>Number of tokens between a qualifier and its name.</summary>
    private const int NameLength = 2;

    /// <summary>Symbols that start an operator.</summary>
    private static readonly string[] Operators = ["<", ">", "!", "=", "-"];

    /// <summary>Comparisons with exact values.</summary>
    private static readonly string[] Exact = ["=", "IN"];

    /// <summary>Comparisons with a range of values.</summary>
    private static readonly string[] Ranges = ["<", ">", "BETWEEN"];

    /// <summary>Finds the columns that are compared with values.</summary>
    /// <param name="condition">Condition as SQL.</param>
    /// <param name="table">Table.</param>
    /// <param name="alias">Name of the table inside the statement.</param>
    /// <returns>Columns with exact values first, then one with a range. Empty when an index cannot help.</returns>
    internal static List<string> Find(string condition, TableModel table, string alias)
    {
        var tokens = PlanTables.Read(condition);
        if (tokens.Exists(static token => token.Is("OR") || token.Is("NOT")))
        {
            return [];
        }

        var columns = new List<string>();
        string? range = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            var kind = Comparison(tokens, index);
            var name = kind == 0 ? null : Left(tokens, index, table, alias) ?? Right(tokens, index, table, alias);
            range ??= kind < 0 ? name : null;
            AddOnce(columns, kind > 0 ? name : null);
        }

        AddOnce(columns, range);
        return columns.Count > Most ? columns[..Most] : columns;
    }

    /// <summary>Determines whether an index starts with the same columns in any order.</summary>
    /// <param name="table">Table.</param>
    /// <param name="columns">Columns of a suggested index.</param>
    /// <returns>The name of the index or key, or null.</returns>
    internal static string? Existing(TableModel table, List<string> columns)
    {
        foreach (var index in table.Indexes)
        {
            if (index.Filter is null && Covers(index.Parts, columns))
            {
                return index.Name;
            }
        }

        foreach (var key in table.Keys)
        {
            if (Covers(key.Columns, columns))
            {
                return key.IsPrimary ? "the primary key" : key.Name;
            }
        }

        return null;
    }

    /// <summary>Adds a column that is not in the list.</summary>
    /// <param name="columns">Columns of the index.</param>
    /// <param name="name">Column, or null.</param>
    private static void AddOnce(List<string> columns, string? name)
    {
        if (name is not null && !columns.Contains(name))
        {
            columns.Add(name);
        }
    }

    /// <summary>Compares the first columns of an index.</summary>
    /// <param name="parts">Columns of the index.</param>
    /// <param name="columns">Wanted columns.</param>
    /// <returns>Whether the index starts with every wanted column.</returns>
    private static bool Covers(IReadOnlyList<string> parts, List<string> columns)
    {
        if (parts.Count < columns.Count)
        {
            return false;
        }

        for (var index = 0; index < columns.Count; index++)
        {
            var part = parts[index].Trim('"', '`', '[', ']');
            if (!columns.Exists(column => column.Equals(part, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds the kind of a comparison.</summary>
    /// <param name="tokens">Condition.</param>
    /// <param name="index">Position.</param>
    /// <returns>One for exact values, minus one for a range, and zero when the position holds no comparison.</returns>
    private static int Comparison(List<PlanToken> tokens, int index)
    {
        var token = tokens[index];

        // Operators with two characters arrive as two symbols, and only the first one counts.
        if (token.Kind is not (SqlTokenKind.Word or SqlTokenKind.Symbol) || (index > 0 && Array.Exists(Operators, tokens[index - 1].Is)))
        {
            return 0;
        }

        if (Array.Exists(Exact, token.Is))
        {
            return 1;
        }

        var isUnequal = token.Is("<") && index + 1 < tokens.Count && tokens[index + 1].Is(">");
        return !isUnequal && Array.Exists(Ranges, token.Is) ? -1 : 0;
    }

    /// <summary>Finds the column on the left side of a comparison.</summary>
    /// <param name="tokens">Condition.</param>
    /// <param name="index">Position of the comparison.</param>
    /// <param name="table">Table.</param>
    /// <param name="alias">Name of the table inside the statement.</param>
    /// <returns>The column, or null for calculated values.</returns>
    private static string? Left(List<PlanToken> tokens, int index, TableModel table, string alias)
    {
        var position = index - 1;
        while (position > 1 && (tokens[position].Is(")") || IsCast(tokens, position)))
        {
            position -= tokens[position].Is(")") ? 1 : 1 + CastLength;
        }

        return Name(tokens, position, table, alias);
    }

    /// <summary>Finds the column on the right side of a comparison.</summary>
    /// <param name="tokens">Condition.</param>
    /// <param name="index">Position of the comparison.</param>
    /// <param name="table">Table.</param>
    /// <param name="alias">Name of the table inside the statement.</param>
    /// <returns>The column, or null for values and functions.</returns>
    private static string? Right(List<PlanToken> tokens, int index, TableModel table, string alias)
    {
        var position = index + 1;
        while (position < tokens.Count && (tokens[position].Is("(") || tokens[position].Is("=")))
        {
            position++;
        }

        // A qualified name ends after the period.
        position += position + 1 < tokens.Count && tokens[position + 1].Is(".") ? NameLength : 0;
        return position + 1 < tokens.Count && tokens[position + 1].Is("(") ? null : Name(tokens, position, table, alias);
    }

    /// <summary>Determines whether a token is the type of a conversion with two colons.</summary>
    /// <param name="tokens">Condition.</param>
    /// <param name="position">Position of the type.</param>
    /// <returns><see langword="true"/> after two colons.</returns>
    private static bool IsCast(List<PlanToken> tokens, int position) => position > CastLength && tokens[position - 1].Is(":") && tokens[position - CastLength].Is(":");

    /// <summary>Reads a column of the table.</summary>
    /// <param name="tokens">Condition.</param>
    /// <param name="position">Position of the last part of the name.</param>
    /// <param name="table">Table.</param>
    /// <param name="alias">Name of the table inside the statement.</param>
    /// <returns>The column, or null for other tables and values.</returns>
    private static string? Name(List<PlanToken> tokens, int position, TableModel table, string alias)
    {
        if (position < 0 || position >= tokens.Count || !tokens[position].IsName)
        {
            return null;
        }

        if (position > 1 && tokens[position - 1].Is(".") && !tokens[position - NameLength].Text.Equals(alias, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (var column in table.Columns)
        {
            if (column.Name.Equals(tokens[position].Text, StringComparison.OrdinalIgnoreCase))
            {
                return column.Name;
            }
        }

        return null;
    }
}
