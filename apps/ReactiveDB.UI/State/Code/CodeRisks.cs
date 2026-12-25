// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Finds statements that remove or change everything in an object.</summary>
internal static class CodeRisks
{
    /// <summary>Label of statements that remove rows.</summary>
    private const string Delete = "Delete every row of";

    /// <summary>Verbs that change rows or objects.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Verbs =
        NativeWords.Lookup("SELECT", "INSERT", "REPLACE", "MERGE", "UPDATE", "DELETE", "TRUNCATE", "DROP", "ALTER", "CREATE", "EXPLAIN", "DECLARE", "SET", "GRANT", "REVOKE");

    /// <summary>Words between a verb and the name of its object.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Fillers =
        NativeWords.Lookup("FROM", "TABLE", "ONLY", "IF", "EXISTS", "CONCURRENTLY", "LOW_PRIORITY", "QUICK", "IGNORE", "COLUMN", "PARTITION");

    /// <summary>Words before the kind of a dropped object.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Kinds =
        NativeWords.Lookup("MATERIALIZED", "TEMPORARY", "TEMP", "FOREIGN", "PERSISTENT", "UNIQUE", "RECURSIVE");

    /// <summary>Parts of a table that hold no data.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Rules =
        NativeWords.Lookup("DEFAULT", "NOT", "CONSTRAINT", "PRIMARY", "FOREIGN", "INDEX", "KEY", "CHECK", "IDENTITY", "EXPRESSION", "TRIGGER");

    /// <summary>Finds the dangerous statements of a script.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Script.</param>
    /// <returns>What they do, in order.</returns>
    internal static List<CodeRisk> Find(CodeSyntax syntax, string sql)
    {
        var result = new List<CodeRisk>();
        foreach (var statement in CodeStatements.Split(syntax, sql))
        {
            var text = sql[statement.Start..statement.End];
            var tokens = CodeStatements.Tokens(syntax, text);
            var verb = FindOutside(tokens, text, 0, Verbs.Contains);
            if (verb >= 0 && tokens[verb].Is(text, "EXPLAIN"))
            {
                verb = FindExplained(tokens, text, verb);
            }

            if (verb < 0)
            {
                continue;
            }

            AddNested(result, tokens, text);
            Read(result, tokens, text, verb);
        }

        return result;
    }

    /// <summary>Finds the statement that EXPLAIN runs to measure it.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="first">Token EXPLAIN.</param>
    /// <returns>The token of its verb, or -1 when only the plan is shown.</returns>
    private static int FindExplained(List<CodeToken> tokens, string text, int first)
    {
        var next = FindOutside(tokens, text, first + 1, Verbs.Contains);
        for (var index = first + 1; index < next; index++)
        {
            if (tokens[index].Is(text, "ANALYZE") || tokens[index].Is(text, "ANALYSE"))
            {
                return tokens[index + 1].Is(text, "FALSE") || tokens[index + 1].Is(text, "OFF") ? -1 : next;
            }
        }

        return -1;
    }

    /// <summary>Reads common table expressions that change rows.</summary>
    /// <param name="risks">Destination.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    private static void AddNested(List<CodeRisk> risks, List<CodeToken> tokens, string text)
    {
        for (var index = 1 + 1; index < tokens.Count; index++)
        {
            if (tokens[index - 1].Is(text, "(") && (tokens[index - 1 - 1].Is(text, "AS") || tokens[index - 1 - 1].Is(text, "MATERIALIZED")))
            {
                Read(risks, tokens, text, index);
            }
        }
    }

    /// <summary>Reads one statement.</summary>
    /// <param name="risks">Destination.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Text of the tokens.</param>
    /// <param name="verb">Token of the verb.</param>
    private static void Read(List<CodeRisk> risks, List<CodeToken> tokens, string text, int verb)
    {
        var token = tokens[verb];
        if (token.Is(text, "DELETE") || token.Is(text, "UPDATE"))
        {
            if (FindOutside(tokens, text, verb, static word => word.Equals("WHERE", StringComparison.OrdinalIgnoreCase)) < 0)
            {
                risks.Add(new(token.Is(text, "DELETE") ? Delete : "Change every row of", NameAfter(tokens, text, ref verb), true));
            }
        }
        else if (token.Is(text, "TRUNCATE"))
        {
            AddNames(risks, tokens, text, verb, Delete);
        }
        else if (token.Is(text, "ALTER"))
        {
            ReadAlter(risks, tokens, text, verb);
        }
        else if (token.Is(text, "DROP"))
        {
            ReadDrop(risks, tokens, text, verb);
        }
    }

    /// <summary>Reads a statement that removes objects.</summary>
    /// <param name="risks">Destination.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="verb">Token of the verb.</param>
    private static void ReadDrop(List<CodeRisk> risks, List<CodeToken> tokens, string text, int verb)
    {
        var kind = verb + 1;
        while (kind < tokens.Count && Kinds.Contains(tokens[kind].In(text)))
        {
            kind++;
        }

        var name = kind < tokens.Count ? tokens[kind].In(text).ToString() : "object";
        AddNames(risks, tokens, text, kind, $"Drop {name.ToLowerInvariant()}", name.Equals("TABLE", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Reads a statement that changes a table, which can remove several columns.</summary>
    /// <param name="risks">Destination.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="verb">Token of the verb.</param>
    private static void ReadAlter(List<CodeRisk> risks, List<CodeToken> tokens, string text, int verb)
    {
        if (verb + 1 >= tokens.Count || !tokens[verb + 1].Is(text, "TABLE"))
        {
            return;
        }

        var table = NameAfter(tokens, text, ref verb);
        for (var drop = Next(verb); drop >= 0 && drop + 1 < tokens.Count; drop = Next(drop + 1))
        {
            if (Rules.Contains(tokens[drop + 1].In(text)))
            {
                continue;
            }

            var place = drop;
            risks.Add(new(tokens[drop + 1].Is(text, "PARTITION") ? "Drop partition" : "Drop column", [.. table, .. NameAfter(tokens, text, ref place)], false) { ChangesStructure = true });
        }

        int Next(int first) => FindOutside(tokens, text, first, static word => word.Equals("DROP", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds a risk for each object of a list.</summary>
    /// <param name="risks">Destination.</param>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Token before the first name.</param>
    /// <param name="label">What happens to the objects.</param>
    /// <param name="removesRows">Whether they contain rows.</param>
    private static void AddNames(List<CodeRisk> risks, List<CodeToken> tokens, string text, int index, string label, bool removesRows = true)
    {
        do
        {
            risks.Add(new(label, NameAfter(tokens, text, ref index), removesRows) { ChangesStructure = true });

            // A routine is named together with the types of its arguments.
            var depth = 0;
            while (index < tokens.Count && (depth > 0 || tokens[index].Is(text, "(")))
            {
                depth += tokens[index].Is(text, "(") ? 1 : 0;
                depth -= tokens[index].Is(text, ")") ? 1 : 0;
                index++;
            }
        }
        while (index < tokens.Count && tokens[index].Is(text, ","));
    }

    /// <summary>Reads the name after a verb and the words that belong to it.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="index">Token before the name. Receives the token after it.</param>
    /// <returns>Parts of the name.</returns>
    private static List<string> NameAfter(List<CodeToken> tokens, string text, ref int index)
    {
        index++;
        while (index < tokens.Count && Fillers.Contains(tokens[index].In(text)))
        {
            index++;
        }

        return CodeNames.Read(tokens, text, ref index);
    }

    /// <summary>Finds a word that is not inside of parentheses.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="text">Statement.</param>
    /// <param name="first">First token.</param>
    /// <param name="matches">Condition for the word.</param>
    /// <returns>The index, or -1 when it does not occur before the end of the statement or of the parentheses around it.</returns>
    private static int FindOutside(List<CodeToken> tokens, string text, int first, Func<ReadOnlySpan<char>, bool> matches)
    {
        var depth = 0;
        for (var index = first; index < tokens.Count && depth >= 0; index++)
        {
            depth += tokens[index].Is(text, "(") ? 1 : 0;
            depth -= tokens[index].Is(text, ")") ? 1 : 0;
            if (depth == 0 && tokens[index].Kind is not (CodeTokenKind.Name or CodeTokenKind.Text) && matches(tokens[index].In(text)))
            {
                return index;
            }
        }

        return -1;
    }
}
