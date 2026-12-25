// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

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

    /// <summary>Leading words of statements that add or remove rows, or that make such changes visible.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> CountWords = Words(["INSERT", "DELETE", "MERGE", "REPLACE", "TRUNCATE", "COPY", "COMMIT", "END"]);

    /// <summary>Leading words of statements that return rows but can also change the source.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ProcedureWords = Words(["EXECUTE", "EXEC", "CALL", "PRAGMA", "EXPLAIN"]);

    /// <summary>Words that start the clause returning written rows.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ReturningWords = Words(["RETURNING", "OUTPUT"]);

    /// <summary>Words that are followed by a name or value, so that a returning word after them is an identifier.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> OperandWords = Words(
        ["INTO", "FROM", "UPDATE", "DELETE", "TABLE", "JOIN", "SET", "WHERE", "AND", "OR", "NOT", "BY", "SELECT", "DISTINCT", "ON", "WHEN", "THEN", "ELSE", "AS", "USING"]);

    /// <summary>Punctuation that can end an expression or a comment.</summary>
    private static readonly SearchValues<char> ExpressionEnds = SearchValues.Create("_)'\"]`/");

    /// <summary>Punctuation that can start an expression or a comment.</summary>
    private static readonly SearchValues<char> ExpressionStarts = SearchValues.Create("_*('\"[`$@?-/");

    /// <summary>Pragmas that change a full-text index.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> IndexPragmas = Words(["create_fts_index", "drop_fts_index"]);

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

        if (Is(words.Current, "PRAGMA"))
        {
            return words.MoveNext() && IndexPragmas.Contains(words.Current) ? StatementKind.Command : StatementKind.Query;
        }

        var kind = Leading(ref words);
        var returns = kind is StatementKind.Query ? ReadsSequence(sql, ref words) : WriteWords.Contains(words.Current) && HasReturningClause(sql, ref words);
        return returns ? StatementKind.Returning : kind;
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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool ChangesCatalog(ReadOnlySpan<char> sql) => HasStatement(sql, CatalogWords);

    /// <summary>Reports whether a script can add or remove rows, so that a table has another number of them.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Whether exact numbers of rows can be different.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool ChangesCounts(ReadOnlySpan<char> sql) => HasStatement(sql, CountWords);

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

    /// <summary>Reports whether a statement of a script starts with one of some words.</summary>
    /// <param name="sql">Script text.</param>
    /// <param name="verbs">Words.</param>
    /// <returns>Whether there is such a statement.</returns>
    private static bool HasStatement(ReadOnlySpan<char> sql, HashSet<string>.AlternateLookup<ReadOnlySpan<char>> verbs)
    {
        var leading = true;
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (leading && verbs.Contains(words.Current))
            {
                return true;
            }

            leading = words.Current is ";";
        }

        return false;
    }

    /// <summary>Reports whether a query takes the next value of a sequence, which changes the sequence.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="words">Enumerator positioned on the first word.</param>
    /// <returns>Whether the function is called.</returns>
    private static bool ReadsSequence(ReadOnlySpan<char> sql, ref SqlWords words)
    {
        while (words.MoveNext())
        {
            if (Is(words.Current, "nextval") && sql[(words.Start + words.Current.Length)..].TrimStart() is ['(', ..])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a write returns the rows that it changed.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="words">Enumerator positioned on the verb.</param>
    /// <returns>Whether it has such a clause.</returns>
    private static bool HasReturningClause(ReadOnlySpan<char> sql, ref SqlWords words)
    {
        var operand = true;
        while (words.MoveNext())
        {
            if (!operand && words.Depth == 0 && ReturningWords.Contains(words.Current) && IsClause(sql, words.Start, words.Current.Length))
            {
                return true;
            }

            operand = OperandWords.Contains(words.Current);
        }

        return false;
    }

    /// <summary>Distinguishes a returning clause from a column or table with the same name.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="start">Offset of the word.</param>
    /// <param name="length">Length of the word.</param>
    /// <returns>Whether an expression ends before the word and another starts after it.</returns>
    private static bool IsClause(ReadOnlySpan<char> sql, int start, int length)
    {
        var before = sql[..start].TrimEnd();
        var after = sql[(start + length)..].TrimStart();
        return !before.IsEmpty
            && (char.IsLetterOrDigit(before[^1]) || ExpressionEnds.Contains(before[^1]))
            && !after.IsEmpty
            && (char.IsLetterOrDigit(after[0]) || ExpressionStarts.Contains(after[0]));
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
