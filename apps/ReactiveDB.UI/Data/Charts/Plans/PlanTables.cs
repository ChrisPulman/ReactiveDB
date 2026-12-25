// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Finds the tables of a statement.</summary>
internal static class PlanTables
{
    /// <summary>Number of tokens between a qualifier and its name.</summary>
    private const int NameLength = 2;

    /// <summary>Words that end the name of a table.</summary>
    private static readonly FrozenSet<string> Keywords = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "WHERE",
        "GROUP",
        "ORDER",
        "LIMIT",
        "HAVING",
        "ON",
        "USING",
        "JOIN",
        "INNER",
        "LEFT",
        "RIGHT",
        "FULL",
        "CROSS",
        "NATURAL",
        "OUTER",
        "UNION",
        "EXCEPT",
        "INTERSECT",
        "WINDOW",
        "QUALIFY",
        "OFFSET",
        "FETCH",
        "FOR",
        "FORCE",
        "USE",
        "IGNORE",
        "TABLESAMPLE",
        "ASOF",
        "SEMI",
        "ANTI",
        "LATERAL",
        "SELECT",
        "VALUES",
        "WITH",
        "STRAIGHT_JOIN");

    /// <summary>Finds the tables in the order of the text. Names that the statement itself defines are left out.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>The tables.</returns>
    internal static List<PlanTable> Find(string sql)
    {
        var tables = new List<PlanTable>();
        var tokens = Read(sql);
        var defined = Defined(tokens);
        for (var index = 0; index < tokens.Count; index++)
        {
            if (!Starts(tokens, index) || Table(tokens, index + 1) is not { } table || (table.Schema is null && defined.Contains(table.Name)))
            {
                continue;
            }

            tables.Add(table);
        }

        return tables;
    }

    /// <summary>Reads the tokens of a text.</summary>
    /// <param name="sql">Statement or condition.</param>
    /// <returns>The tokens.</returns>
    internal static List<PlanToken> Read(string sql)
    {
        var result = new List<PlanToken>();
        var tokens = new SqlTokens(sql);
        while (tokens.MoveNext())
        {
            result.Add(new(tokens.Name, tokens.Kind, tokens.Depth));
        }

        return result;
    }

    /// <summary>Finds the names of common table expressions.</summary>
    /// <param name="tokens">Statement.</param>
    /// <returns>Names in front of <c>AS (</c>.</returns>
    private static HashSet<string> Defined(List<PlanToken> tokens)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < tokens.Count - 1; index++)
        {
            if (tokens[index].Is("AS") && tokens[index + 1].Is("(") && tokens[index - 1].IsName)
            {
                _ = names.Add(tokens[index - 1].Text);
            }
        }

        return names;
    }

    /// <summary>Determines whether a table can follow a token.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="index">Position of the token.</param>
    /// <returns><see langword="true"/> after FROM, JOIN and a comma between tables.</returns>
    private static bool Starts(List<PlanToken> tokens, int index)
    {
        if (tokens[index].Is("FROM") || tokens[index].Is("JOIN"))
        {
            return true;
        }

        if (!tokens[index].Is(","))
        {
            return false;
        }

        // A comma separates tables only when the nearest clause of the same level is FROM.
        for (var position = index - 1; position >= 0 && tokens[position].Depth >= tokens[index].Depth; position--)
        {
            if (tokens[position].Depth == tokens[index].Depth && tokens[position] is { Kind: SqlTokenKind.Word } token && (token.Is("FROM") || Keywords.Contains(token.Text)))
            {
                return token.Is("FROM");
            }
        }

        return false;
    }

    /// <summary>Reads a table with its alias.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="index">Position of the first name.</param>
    /// <returns>The table, or null for a subquery or a function.</returns>
    private static PlanTable? Table(List<PlanToken> tokens, int index)
    {
        if (index >= tokens.Count || !IsName(tokens[index]))
        {
            return null;
        }

        string? schema = null;
        var name = tokens[index].Text;
        while (index + NameLength < tokens.Count && tokens[index + 1].Is(".") && tokens[index + NameLength].IsName)
        {
            index += NameLength;
            (schema, name) = (name, tokens[index].Text);
        }

        index++;
        return index < tokens.Count && tokens[index].Is("(") ? null : new(name, schema, Alias(tokens, index) ?? name);
    }

    /// <summary>Reads the other name of a table.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="index">Position after the table.</param>
    /// <returns>The name, or null.</returns>
    private static string? Alias(List<PlanToken> tokens, int index)
    {
        index += index < tokens.Count && tokens[index].Is("AS") ? 1 : 0;
        return index < tokens.Count && IsName(tokens[index]) ? tokens[index].Text : null;
    }

    /// <summary>Determines whether a token names something.</summary>
    /// <param name="token">Token.</param>
    /// <returns><see langword="false"/> for keywords.</returns>
    private static bool IsName(PlanToken token) => token.IsName && (token.Kind is SqlTokenKind.Name || !Keywords.Contains(token.Text));
}
