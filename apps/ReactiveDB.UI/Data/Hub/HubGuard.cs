// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Recognizes the kind of a statement, and explains statements that cannot use combined tables.</summary>
internal static class HubGuard
{
    /// <summary>Symbol between a schema and a name.</summary>
    private const string Dot = ".";

    /// <summary>Word before the name of a table.</summary>
    private const string Table = "TABLE";

    /// <summary>Words that start a statement that changes something.</summary>
    private static readonly FrozenSet<string> Changes =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "INSERT", "DELETE", "UPDATE", "TRUNCATE", "DROP", "ALTER", "MERGE", "CREATE", "COMMENT");

    /// <summary>Words that start a change whose conditions the engine only accepts for its own tables.</summary>
    private static readonly FrozenSet<string> Combining = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "UPDATE", "DELETE", "MERGE");

    /// <summary>Words between the start of a statement and the name of what it changes.</summary>
    private static readonly FrozenSet<string> Fillers = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "OR REPLACE IGNORE ABORT INTO FROM TABLE VIEW MACRO FUNCTION TEMP TEMPORARY IF NOT EXISTS ON".Split(' '));

    /// <summary>Things that keep the text of a query to run it later.</summary>
    private static readonly FrozenSet<string> Lasting = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "VIEW", "MACRO", "FUNCTION", "TRIGGER");

    /// <summary>Words that describe a relation.</summary>
    private static readonly FrozenSet<string> Descriptions = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "DESCRIBE", "DESC", "SUMMARIZE", "PIVOT", "UNPIVOT", Table);

    /// <summary>Reports whether a statement such as DESCRIBE names a relation without FROM.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="next">Token at which reading starts.</param>
    /// <returns>Whether a relation follows.</returns>
    internal static bool DescribesRelation(IReadOnlyList<StoredToken> tokens, out int next)
    {
        next = 0;
        while (next < tokens.Count && (tokens[next].Is("EXPLAIN") || tokens[next].Is("ANALYZE")))
        {
            next++;
        }

        var describes = next < tokens.Count && tokens[next].Kind is StoredTokenKind.Word && Descriptions.Contains(tokens[next].Text);
        next += describes ? 1 : 0;
        return describes;
    }

    /// <summary>Reports whether a statement lists the tables, of which the engine knows only its own.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="hasSources">Whether the sources of the tables are listed too.</param>
    /// <returns>Whether the statement is SHOW TABLES or SHOW ALL TABLES.</returns>
    internal static bool ListsTables(IReadOnlyList<StoredToken> tokens, out bool hasSources)
    {
        const int length = 2;
        hasSources = tokens.Count == length + 1 && tokens[1].Is("ALL");
        return (hasSources || tokens.Count == length) && tokens[0].Is("SHOW") && tokens[^1].Is("TABLES");
    }

    /// <summary>Reports whether a statement returns a complete relation without SELECT.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="use">Place that reads a table.</param>
    /// <returns>Whether the word TABLE stands before the relation.</returns>
    internal static bool IsShort(IReadOnlyList<StoredToken> tokens, HubUse use) => use.FirstToken > 0 && tokens[use.FirstToken - 1].Is(Table);

    /// <summary>Reports whether a relation after its name needs a query, because the statement accepts no expression.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="use">Place that reads a table.</param>
    /// <returns>Whether the relation is described.</returns>
    internal static bool NeedsQuery(IReadOnlyList<StoredToken> tokens, HubUse use) => use.FirstToken > 0
        && (tokens[use.FirstToken - 1].Is("DESCRIBE") || tokens[use.FirstToken - 1].Is("DESC") || tokens[use.FirstToken - 1].Is("SUMMARIZE"));

    /// <summary>Refuses a statement that would change a combined table or keep a query that uses one.</summary>
    /// <param name="parser">Statement.</param>
    /// <param name="find">Finds a combined table by name.</param>
    /// <exception cref="InvalidOperationException">The statement cannot work.</exception>
    internal static void Check(HubParser parser, Func<string, HubTable?> find)
    {
        var tokens = parser.Tokens;
        if (tokens.Count == 0 || tokens[0].Kind is not StoredTokenKind.Word)
        {
            return;
        }

        if (Changes.Contains(tokens[0].Text) && Target(tokens, find) is { } target)
        {
            throw new InvalidOperationException($"{target.Name} belongs to {target.Source.Name} and can only be read here. Change it in {target.Source.Name}, or choose another name.");
        }

        if (parser.Uses.Count == 0)
        {
            return;
        }

        var name = parser.Uses[0].Table.Name;
        if (IsLasting(tokens))
        {
            throw new InvalidOperationException($"Views, functions and prepared statements can only use tables in memory. Choose 'Load into memory' for {name} first.");
        }

        if (Combining.Contains(tokens[0].Text))
        {
            throw new InvalidOperationException($"{tokens[0].Text.ToUpperInvariant()} can only use tables in memory. Choose 'Load into memory' for {name} first.");
        }
    }

    /// <summary>Finds the combined table that a statement would change.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="find">Finds a combined table by name.</param>
    /// <returns>The table, or null.</returns>
    private static HubTable? Target(IReadOnlyList<StoredToken> tokens, Func<string, HubTable?> find)
    {
        const int qualifier = 2;
        var index = TargetStart(tokens);
        if (index + qualifier < tokens.Count && tokens[index].Is(NativeNames.DefaultSchema) && tokens[index + 1].IsSymbol(Dot))
        {
            index += qualifier;
        }

        var isQualified = index + 1 < tokens.Count && tokens[index + 1].IsSymbol(Dot);
        return index < tokens.Count && !isQualified && tokens[index].IsName ? find(tokens[index].Text) : null;
    }

    /// <summary>Finds the name of what a statement changes.</summary>
    /// <param name="tokens">Statement.</param>
    /// <returns>First token of the name, which is after the last token when there is none.</returns>
    private static int TargetStart(IReadOnlyList<StoredToken> tokens)
    {
        var index = 1;
        if (tokens.Count > 1 && (tokens[1].Is("INDEX") || tokens[1].Is("UNIQUE")))
        {
            while (index < tokens.Count && !tokens[index].Is("ON"))
            {
                index++;
            }

            return index + 1;
        }

        while (index < tokens.Count && tokens[index].Kind is StoredTokenKind.Word && Fillers.Contains(tokens[index].Text))
        {
            index++;
        }

        return index;
    }

    /// <summary>Reports whether a statement keeps the text of a query.</summary>
    /// <param name="tokens">Statement.</param>
    /// <returns>Whether the query runs later.</returns>
    private static bool IsLasting(IReadOnlyList<StoredToken> tokens)
    {
        if (!tokens[0].Is("CREATE"))
        {
            return tokens[0].Is("PREPARE");
        }

        for (var index = 1; index < tokens.Count && !tokens[index].Is("TABLE"); index++)
        {
            if (tokens[index].Kind is StoredTokenKind.Word && Lasting.Contains(tokens[index].Text))
            {
                return true;
            }
        }

        return false;
    }
}
