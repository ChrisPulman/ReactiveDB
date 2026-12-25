// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Refuses statements that could change a server while a connection only reads.</summary>
internal static class ReadOnlyScript
{
    /// <summary>First words of statements that read, or that only affect the connection.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ReadWords = ProviderScript.Words(
        [
            "SELECT", "WITH", "VALUES", "TABLE", "SHOW", "HELP", "USE", "COMMIT", "ROLLBACK", "END", "SAVEPOINT", "RELEASE", "DECLARE", "FETCH", "CLOSE", "PRINT",
        ]);

    /// <summary>First words of statements that show how another statement would run.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> PlanWords = ProviderScript.Words(["EXPLAIN", "DESCRIBE", "DESC"]);

    /// <summary>First words of statements that change the settings of the connection.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SettingWords = ProviderScript.Words(["SET", "RESET", "BEGIN", "START"]);

    /// <summary>Words that change data, wherever they stand in a query.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ChangeWords = ProviderScript.Words(
        ["INSERT", "UPDATE", "DELETE", "MERGE", "INTO", "NEXTVAL", "SETVAL", "SET_CONFIG"]);

    /// <summary>Words that take a number from a sequence, which changes the sequence.</summary>
    private static readonly string[] SequenceWords = ["NEXT", "VALUE", "FOR"];

    /// <summary>Words that lift the restriction or reach beyond the connection when they stand in a setting.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ReleaseWords = ProviderScript.Words(
        ["WRITE", "GLOBAL", "PERSIST", "PERSIST_ONLY", "PASSWORD", "TRANSACTION_READ_ONLY", "DEFAULT_TRANSACTION_READ_ONLY", "TX_READ_ONLY", "SLAVE", "REPLICA", "GROUP_REPLICATION"]);

    /// <summary>Words that start another SQL Server statement without a semicolon.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> StatementWords = ProviderScript.Words(
        [
            "ALTER", "BACKUP", "BULK", "CREATE", "DBCC", "DENY", "DISABLE", "DROP", "ENABLE", "EXEC", "EXECUTE", "GRANT", "KILL", "OPENQUERY", "OPENROWSET", "RECONFIGURE", "RESTORE",
            "REVOKE", "SHUTDOWN", "TRUNCATE", "WRITETEXT",
        ]);

    /// <summary>Checks a script before any part of it runs.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="sql">Script text.</param>
    /// <exception cref="InvalidOperationException">A statement could change the source.</exception>
    internal static void Check(ProviderDialect dialect, string sql)
    {
        // SQLite opens the file for reading, so the engine itself refuses every change.
        if (dialect == ProviderDialect.Sqlite)
        {
            return;
        }

        var forbidden = ChangeWords;
        var isFirst = true;
        var taken = 0;
        var words = new SqlWords(ProviderScript.Searchable(dialect, sql));
        while (words.MoveNext())
        {
            if (words.Current is ";")
            {
                (isFirst, taken) = (true, 0);
                continue;
            }

            taken = CountSequenceWords(taken, words.Current);
            if (taken == SequenceWords.Length)
            {
                throw Refusal(string.Join(' ', SequenceWords));
            }

            if (isFirst ? !IsRead(dialect, words.Current) : forbidden.Contains(words.Current) || IsStatement(dialect, words.Current))
            {
                throw Refusal(words.Current.ToString().ToUpperInvariant());
            }

            if (!isFirst)
            {
                continue;
            }

            forbidden = Forbidden(words.Current);
            isFirst = false;
        }
    }

    /// <summary>Explains why a script was not run.</summary>
    /// <param name="words">Refused words.</param>
    /// <returns>The exception.</returns>
    private static InvalidOperationException Refusal(string words) =>
        new($"'{words}' was not run, because this connection is read-only, and nothing else in the script was run. To make changes, open the source again without 'Refuse changes'.");

    /// <summary>Counts how many of the words that take a number from a sequence stand together.</summary>
    /// <param name="count">Number of these words before the word.</param>
    /// <param name="word">Word.</param>
    /// <returns>The number with the word.</returns>
    private static int CountSequenceWords(int count, ReadOnlySpan<char> word)
    {
        if (word.Equals(SequenceWords[count], StringComparison.OrdinalIgnoreCase))
        {
            return count + 1;
        }

        // A column can be called NEXT too.
        return word.Equals(SequenceWords[0], StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>Reports whether a statement may start with a word.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="word">First word.</param>
    /// <returns>Whether it only reads.</returns>
    private static bool IsRead(ProviderDialect dialect, ReadOnlySpan<char> word) =>
        ReadWords.Contains(word) || PlanWords.Contains(word) || SettingWords.Contains(word) || (dialect == ProviderDialect.SqlServer && word.Equals("GO", StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether a word starts another statement of SQL Server, which needs no semicolon before it.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="word">Word after the first.</param>
    /// <returns>Whether the statement is refused.</returns>
    private static bool IsStatement(ProviderDialect dialect, ReadOnlySpan<char> word) => dialect == ProviderDialect.SqlServer && (StatementWords.Contains(word) || ChangeWords.Contains(word));

    /// <summary>Selects the words that a statement must not contain.</summary>
    /// <param name="first">First word.</param>
    /// <returns>The refused words. A plan is only shown, and the server refuses to run it.</returns>
    private static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Forbidden(ReadOnlySpan<char> first)
    {
        if (PlanWords.Contains(first))
        {
            return PlanWords;
        }

        return SettingWords.Contains(first) ? ReleaseWords : ChangeWords;
    }
}
