// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.UI.Data;

/// <summary>Divides scripts for relational sources without disturbing how each of them runs statements.</summary>
internal static class ProviderScript
{
    /// <summary>Characters that start escapes, quoted bodies or comments on some servers only.</summary>
    private static readonly SearchValues<char> Ambiguous = SearchValues.Create(@"\$#");

    /// <summary>Words that give a query side effects.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ChangeWords = Words(["INSERT", "UPDATE", "DELETE", "MERGE", "INTO", "NEXTVAL", "SETVAL"]);

    /// <summary>Words that start another SQL Server statement, which needs no semicolon before it.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> StatementWords = Words(
        [
            "ALTER", "BACKUP", "BEGIN", "BULK", "COMMIT", "CREATE", "DBCC", "DECLARE", "DENY", "DISABLE", "DROP", "ENABLE", "EXEC", "EXECUTE", "GRANT", "IF", "KILL", "PRINT",
            "RAISERROR", "RECONFIGURE", "RESTORE", "RETURN", "REVERT", "REVOKE", "ROLLBACK", "SAVE", "SET", "SHUTDOWN", "THROW", "TRUNCATE", "USE", "WAITFOR", "WHILE",
        ]);

    /// <summary>Words that combine two SELECT parts into one statement.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SetWords = Words(["UNION", "ALL", "EXCEPT", "INTERSECT"]);

    /// <summary>Words that can open or close a transaction.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TransactionWords = Words(
        ["BEGIN", "START", "COMMIT", "ROLLBACK", "END", "ABORT", "PREPARE", "AUTOCOMMIT", "IMPLICIT_TRANSACTIONS", "CALL", "EXEC", "EXECUTE", "XA"]);

    /// <summary>Divides a script. Servers receive whole scripts, except that queries are sent one by one so that each can stop at the row limit.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="sql">Script text.</param>
    /// <returns>Parts in order, without empty ones.</returns>
    internal static List<ProviderUnit> Split(ProviderDialect dialect, string sql)
    {
        var result = new List<ProviderUnit>();
        if (dialect == ProviderDialect.Sqlite)
        {
            AddStatements(result, sql, sql, SqlScript.IsReadOnly(sql) && !HasChange(sql), SqliteNative.IsComplete);
            return result;
        }

        var batches = dialect == ProviderDialect.SqlServer ? TransactSql.Batches(sql) : [(sql, 1)];
        foreach (var (batch, repeat) in batches)
        {
            var text = Searchable(dialect, batch);
            if (repeat == 1 && AreQueries(dialect, batch, text))
            {
                AddStatements(result, batch, text, true, null);
            }
            else if (HasWord(text))
            {
                result.Add(new(batch, false, repeat));
            }
        }

        return result;
    }

    /// <summary>Selects the text in which keywords can be recognized. Where quoting is uncertain, quoted text is searched too.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="sql">Script text.</param>
    /// <returns>Text of the same length.</returns>
    internal static string Searchable(ProviderDialect dialect, string sql)
    {
        if (dialect == ProviderDialect.SqlServer)
        {
            return TransactSql.Mask(sql);
        }

        return IsAmbiguous(sql) ? Unquoted(sql) : sql;
    }

    /// <summary>Reports whether a script can open or close a transaction.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Whether the state of the connection should be read afterwards.</returns>
    internal static bool MentionsTransaction(string sql)
    {
        var words = new SqlWords(Unquoted(sql));
        while (words.MoveNext())
        {
            if (TransactionWords.Contains(words.Current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether text contains anything to run.</summary>
    /// <param name="text">Text in which keywords can be recognized.</param>
    /// <returns>Whether it is more than comments and semicolons.</returns>
    internal static bool HasWord(ReadOnlySpan<char> text)
    {
        var words = new SqlWords(text);
        while (words.MoveNext())
        {
            if (words.Current is not ";")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates a keyword set that can be searched without allocating.</summary>
    /// <param name="words">Keywords.</param>
    /// <returns>The span lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Words(string[] words) =>
        new HashSet<string>(words, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Adds each statement of a script.</summary>
    /// <param name="units">Destination.</param>
    /// <param name="sql">Script text.</param>
    /// <param name="text">Text of the same length that is searched for semicolons.</param>
    /// <param name="areQueries">Whether the statements have no side effects.</param>
    /// <param name="isComplete">Decides whether a part ending in a semicolon is a whole statement, or null when all are.</param>
    private static void AddStatements(List<ProviderUnit> units, string sql, string text, bool areQueries, Func<string, bool>? isComplete)
    {
        var start = 0;
        var hasWord = false;
        var words = new SqlWords(text);
        while (words.MoveNext())
        {
            if (words.Current is not ";")
            {
                hasWord = true;
                continue;
            }

            var end = words.Start + 1;
            if (hasWord && isComplete?.Invoke(sql[start..end]) is false)
            {
                continue;
            }

            Add(end);
        }

        Add(sql.Length);

        void Add(int end)
        {
            if (hasWord)
            {
                units.Add(new(sql[start..end].Trim(), areQueries));
            }

            hasWord = false;
            start = end;
        }
    }

    /// <summary>Reports whether a script consists of queries that can be sent and abandoned one by one.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="sql">Script text.</param>
    /// <param name="text">Text in which keywords can be recognized.</param>
    /// <returns>Whether no statement has side effects.</returns>
    private static bool AreQueries(ProviderDialect dialect, string sql, string text)
    {
        // A semicolon can be part of a literal when quoting is uncertain.
        var isUncertain = dialect != ProviderDialect.SqlServer && IsAmbiguous(sql) && sql.AsSpan().TrimEnd().TrimEnd(';').Contains(';');
        return !isUncertain && SqlScript.IsReadOnly(text) && !HasChange(text) && (dialect != ProviderDialect.SqlServer || !HasOtherStatement(text));
    }

    /// <summary>Reports whether quoting depends on the server.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Whether quoted regions cannot be recognized for certain.</returns>
    private static bool IsAmbiguous(string sql) => sql.AsSpan().ContainsAny(Ambiguous) || sql.Contains("/*!", StringComparison.Ordinal);

    /// <summary>Replaces everything except words and semicolons with spaces.</summary>
    /// <param name="sql">Script text.</param>
    /// <returns>Text of the same length.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Unquoted(string sql) => string.Create(sql.Length, sql, static (target, source) =>
    {
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = char.IsLetterOrDigit(source[index]) || source[index] is '_' or ';' ? source[index] : ' ';
        }
    });

    /// <summary>Reports whether a query also changes something.</summary>
    /// <param name="text">Text in which keywords can be recognized.</param>
    /// <returns>Whether a word with side effects was found.</returns>
    private static bool HasChange(string text)
    {
        var words = new SqlWords(text);
        while (words.MoveNext())
        {
            if (ChangeWords.Contains(words.Current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a SQL Server query is followed by another statement without a semicolon.</summary>
    /// <param name="text">Text in which keywords can be recognized.</param>
    /// <returns>Whether later statements would be lost by abandoning the first.</returns>
    private static bool HasOtherStatement(string text)
    {
        var hasSelect = false;
        var isCombined = false;
        var words = new SqlWords(text);
        while (words.MoveNext())
        {
            var isSelect = words.Depth == 0 && !isCombined && words.Current.Equals("SELECT", StringComparison.OrdinalIgnoreCase);
            if ((isSelect && hasSelect) || StatementWords.Contains(words.Current))
            {
                return true;
            }

            hasSelect = (hasSelect || isSelect) && words.Current is not ";";
            isCombined = words.Depth == 0 ? SetWords.Contains(words.Current) : isCombined;
        }

        return false;
    }
}
