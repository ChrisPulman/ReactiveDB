// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Splits and classifies SQL without interpreting a particular dialect.</summary>
internal static class SqlScript
{
    /// <summary>Leading words of statements that only read.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> QueryWords = Words(
        ["SELECT", "FROM", "VALUES", "SHOW", "DESCRIBE", "DESC", "EXPLAIN", "PRAGMA", "SUMMARIZE", "TABLE", "EXECUTE", "EXEC", "CALL", "PIVOT", "UNPIVOT"]);

    /// <summary>Leading words of statements that change rows.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> WriteWords = Words(["INSERT", "UPDATE", "DELETE", "MERGE", "REPLACE"]);

    /// <summary>Leading words of statements that change the catalog.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> CatalogWords = Words(
        ["CREATE", "DROP", "ALTER", "ATTACH", "DETACH", "IMPORT", "RENAME", "BEGIN"]);

    /// <summary>Leading words of statements that return rows but can also change the source.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ProcedureWords = Words(["EXECUTE", "EXEC", "CALL", "PRAGMA", "EXPLAIN"]);

    /// <summary>Words that make a write, or a sequence read, return rows.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ReturningWords = Words(["RETURNING", "OUTPUT"]);

    /// <summary>Splits a script at semicolons outside comments and quoted text.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Nonempty statements in order.</returns>
    internal static List<string> Split(string sql)
    {
        var result = new List<string>();
        var start = 0;
        var hasWord = false;
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (words.Current is not ";")
            {
                hasWord = true;
                continue;
            }

            Add(sql.AsSpan(start, words.Start - start));
            start = words.Start + 1;
        }

        Add(sql.AsSpan(start));
        return result;

        void Add(ReadOnlySpan<char> statement)
        {
            if (hasWord)
            {
                result.Add(statement.Trim().ToString());
            }

            hasWord = false;
        }
    }

    /// <summary>Classifies one statement by its leading words.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>The submission kind.</returns>
    internal static StatementKind Classify(ReadOnlySpan<char> sql)
    {
        var words = new SqlWords(sql);
        if (!words.MoveNext())
        {
            return StatementKind.Command;
        }

        if (Is(words.Current, "BEGIN") || Is(words.Current, "START"))
        {
            return StatementKind.Transaction;
        }

        var kind = Leading(ref words);
        var waiting = kind is StatementKind.Command;
        while (words.MoveNext())
        {
            if (waiting && words.Depth == 0 && ReturningWords.Contains(words.Current))
            {
                return StatementKind.Returning;
            }

            if (kind is StatementKind.Query && Is(words.Current, "nextval"))
            {
                return StatementKind.Returning;
            }
        }

        return kind;
    }

    /// <summary>Reports whether a script can be run again without changing the source.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Whether every statement is an ordinary query.</returns>
    internal static bool IsReadOnly(string sql)
    {
        var statements = Split(sql);
        foreach (var statement in statements)
        {
            var words = new SqlWords(statement);
            if (Classify(statement) is not StatementKind.Query || !words.MoveNext() || ProcedureWords.Contains(words.Current))
            {
                return false;
            }
        }

        return statements.Count != 0;
    }

    /// <summary>Reports whether a script can add, remove or rename catalog entries.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Whether the explorer should refresh.</returns>
    internal static bool ChangesCatalog(ReadOnlySpan<char> sql)
    {
        var leading = true;
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (leading && CatalogWords.Contains(words.Current))
            {
                return true;
            }

            leading = words.Current is ";";
        }

        return false;
    }

    /// <summary>Finds the relation named after the first FROM.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>The unquoted relation name, or null.</returns>
    internal static string? SourceName(ReadOnlySpan<char> sql)
    {
        var found = false;
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (found)
            {
                return words.Current.ToString();
            }

            found = Is(words.Current, "FROM");
        }

        return null;
    }

    /// <summary>Resolves the kind, looking past named queries for the statement they feed.</summary>
    /// <param name="words">Enumerator positioned on the first word.</param>
    /// <returns>The kind ignoring returned rows.</returns>
    private static StatementKind Leading(ref SqlWords words)
    {
        if (!Is(words.Current, "WITH"))
        {
            return QueryWords.Contains(words.Current) ? StatementKind.Query : StatementKind.Command;
        }

        while (words.MoveNext())
        {
            if (words.Depth != 0)
            {
                continue;
            }

            if (WriteWords.Contains(words.Current))
            {
                return StatementKind.Command;
            }

            if (QueryWords.Contains(words.Current))
            {
                break;
            }
        }

        return StatementKind.Query;
    }

    /// <summary>Compares a keyword without regard to case.</summary>
    /// <param name="word">Input word.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether they match.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Is(ReadOnlySpan<char> word, string keyword) => word.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>Creates a keyword set that can be searched without allocating.</summary>
    /// <param name="words">Keywords.</param>
    /// <returns>The span lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Words(string[] words) =>
        new HashSet<string>(words, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();
}
