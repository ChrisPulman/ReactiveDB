// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Decides where ReactiveDB statements must run.</summary>
internal static class NativeStatement
{
    /// <summary>Statements recognized by their first word alone.</summary>
    private static readonly Dictionary<string, NativeRoute>.AlternateLookup<ReadOnlySpan<char>> Verbs = new Dictionary<string, NativeRoute>(StringComparer.OrdinalIgnoreCase)
    {
        ["USE"] = NativeRoute.Use,
        ["ATTACH"] = NativeRoute.Attach,
        ["DETACH"] = NativeRoute.Detach,
        ["EXECUTE"] = NativeRoute.Execute,
        ["BEGIN"] = NativeRoute.Begin,
        ["START"] = NativeRoute.Begin,
        ["COMMIT"] = NativeRoute.Commit,
        ["END"] = NativeRoute.Commit,
        ["ROLLBACK"] = NativeRoute.Rollback,
        ["ABORT"] = NativeRoute.Rollback,
        ["SAVEPOINT"] = NativeRoute.Savepoint,
        ["RELEASE"] = NativeRoute.Savepoint,
        ["LOAD"] = NativeRoute.Maintenance,
        ["INSTALL"] = NativeRoute.Maintenance,
        ["ANALYZE"] = NativeRoute.Maintenance,
        ["CHECKPOINT"] = NativeRoute.Maintenance,
        ["FORCE"] = NativeRoute.Maintenance,
        ["SET"] = NativeRoute.Database,
        ["RESET"] = NativeRoute.Database,
        ["PREPARE"] = NativeRoute.Database,
        ["DEALLOCATE"] = NativeRoute.Database,
        ["COPY"] = NativeRoute.Database,
        ["EXPORT"] = NativeRoute.Database,
        ["IMPORT"] = NativeRoute.Database,
    }.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Objects that a connection cannot change once a schema or attached database is selected.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Objects = NativeWords.Lookup("TEMP", "TEMPORARY", "SEQUENCE", "INDEX", "UNIQUE", "MACRO", "FUNCTION");

    /// <summary>Words that start a catalog change.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> CatalogVerbs = NativeWords.Lookup("CREATE", "ALTER", "DROP");

    /// <summary>Commands that change settings of the open database but nothing in its file.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SettingVerbs = NativeWords.Lookup("SET", "RESET", "PREPARE", "DEALLOCATE", "LOAD", "INSTALL", "ANALYZE", "EXPORT");

    /// <summary>Verbs followed by the table that they change.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ChangeVerbs = NativeWords.Lookup(
        "INSERT",
        "UPDATE",
        "DELETE",
        "MERGE",
        "REPLACE",
        "TRUNCATE",
        "ALTER",
        "DROP");

    /// <summary>Words between such a verb and its table.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ChangeFillers = NativeWords.Lookup("INTO", "FROM", "TABLE", "IF", "EXISTS", "ONLY", "OR", "REPLACE", "IGNORE");

    /// <summary>Settings that select a schema.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SchemaSettings = NativeWords.Lookup("SCHEMA", "SEARCH_PATH");

    /// <summary>Table functions that a connection cannot read inside a write.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TableFunctions = NativeWords.Lookup("range", "generate_series", "unnest");

    /// <summary>Finds the part of ReactiveDB that has to run a statement.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The route.</returns>
    internal static NativeRoute Route(string sql)
    {
        var words = new SqlWords(sql);
        if (!words.MoveNext())
        {
            return NativeRoute.Connection;
        }

        var verb = words.Current;
        if (IsCheckpointCall(words))
        {
            return NativeRoute.Maintenance;
        }

        if (Verbs.TryGetValue(verb, out var route))
        {
            return route switch
            {
                NativeRoute.Rollback when Mentions(sql, "TO") => NativeRoute.Savepoint,
                NativeRoute.Database when words.MoveNext() && SchemaSettings.Contains(words.Current) => NativeRoute.Use,
                _ => route,
            };
        }

        if (FileFunction.IsUsed(sql))
        {
            return NativeRoute.Files;
        }

        return CatalogVerbs.Contains(verb) && ChangesObject(ref words) ? NativeRoute.Database : RouteWrite(sql, verb);
    }

    /// <summary>Reports whether a statement leaves the stored data unchanged although it is a command.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>Whether it needs no turn to write.</returns>
    internal static bool ChangesOnlySettings(string sql)
    {
        var words = new SqlWords(sql);
        return words.MoveNext() && (SettingVerbs.Contains(words.Current) || (words.Current.Equals("COPY", StringComparison.OrdinalIgnoreCase) && CopiesToFile(ref words)));
    }

    /// <summary>Removes comments before the first word, which maintenance commands do not accept.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The statement from its first word.</returns>
    internal static string FromFirstWord(string sql)
    {
        var words = new SqlWords(sql);
        return words.MoveNext() ? sql[words.Start..] : sql;
    }

    /// <summary>Removes comments, except inside quoted text.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The statement with a space in place of every comment.</returns>
    internal static string WithoutComments(string sql)
    {
        var output = new StringBuilder(sql.Length);
        for (var index = 0; index < sql.Length; index++)
        {
            var rest = sql.AsSpan(index);
            var length = rest switch
            {
                ['-', '-', ..] => rest.IndexOf('\n'),
                ['/', '*', ..] => rest.IndexOf("*/", StringComparison.Ordinal) + 1,
                ['\'', ..] => rest[1..].IndexOf('\'') + 1,
                _ => 0,
            };
            if (rest[0] is '\'' && length > 0)
            {
                _ = output.Append(rest[..(length + 1)]);
            }
            else if (rest is ['-', '-', ..] or ['/', '*', ..])
            {
                _ = output.Append(' ');
                length = length <= 0 ? rest.Length : length;
            }
            else
            {
                _ = output.Append(rest[0]);
            }

            index += length;
        }

        return output.ToString().Trim();
    }

    /// <summary>Reads the word after the verb, such as the name of a prepared statement.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The word, or empty text.</returns>
    internal static string SecondWord(string sql)
    {
        var words = new SqlWords(sql);
        return words.MoveNext() && words.MoveNext() ? words.Current.ToString() : string.Empty;
    }

    /// <summary>Finds the table that a statement changes.</summary>
    /// <param name="sql">One statement, which can start with named queries or PREPARE.</param>
    /// <returns>The table name without its schema, or null when the statement changes no table.</returns>
    internal static string? ChangedTable(string sql)
    {
        var words = new SqlWords(sql);
        do
        {
            if (!words.MoveNext())
            {
                return null;
            }
        }
        while (words.Depth != 0 || !ChangeVerbs.Contains(words.Current));

        do
        {
            if (!words.MoveNext())
            {
                return null;
            }
        }
        while (ChangeFillers.Contains(words.Current));

        var end = words.Start + words.Current.Length;
        while (end < sql.Length && sql[end] is '.' && words.MoveNext())
        {
            end = words.Start + words.Current.Length;
        }

        return words.Current.ToString();
    }

    /// <summary>Compares the first word of a statement.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="verb">Expected word.</param>
    /// <returns>Whether they match.</returns>
    internal static bool StartsWith(string sql, string verb)
    {
        var words = new SqlWords(sql);
        return words.MoveNext() && words.Current.Equals(verb, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reports whether a word occurs outside comments and quoted text.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="word">Expected word.</param>
    /// <returns>Whether it was found.</returns>
    internal static bool Mentions(ReadOnlySpan<char> sql, string word)
    {
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (words.Current.Equals(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the route of a statement that can change rows.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="verb">Its first word.</param>
    /// <returns>The route.</returns>
    private static NativeRoute RouteWrite(string sql, ReadOnlySpan<char> verb)
    {
        if (SqlScript.Classify(sql) is StatementKind.Query)
        {
            return NativeRoute.Connection;
        }

        return verb.Equals("PRAGMA", StringComparison.OrdinalIgnoreCase) || ReadsGeneratedRows(sql) ? NativeRoute.Database : NativeRoute.Connection;
    }

    /// <summary>Finds the direction of a COPY statement after the table, or the query in parentheses, that it names first.</summary>
    /// <param name="words">Enumerator positioned on the verb.</param>
    /// <returns>Whether rows leave the database.</returns>
    private static bool CopiesToFile(ref SqlWords words)
    {
        while (words.MoveNext())
        {
            if (words.Depth == 0 && words.Current.Equals("TO", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (words.Depth == 0 && words.Current.Equals("FROM", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Recognizes objects that need the database, looking past OR REPLACE.</summary>
    /// <param name="words">Enumerator positioned on the verb.</param>
    /// <returns>Whether the object is one of them.</returns>
    private static bool ChangesObject(ref SqlWords words)
    {
        while (words.MoveNext())
        {
            if (Objects.Contains(words.Current))
            {
                return true;
            }

            if (!words.Current.Equals("OR", StringComparison.OrdinalIgnoreCase) && !words.Current.Equals("REPLACE", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Reports whether a write reads a table function or a named query.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>Whether a connection could reject it.</returns>
    private static bool ReadsGeneratedRows(ReadOnlySpan<char> sql)
    {
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (words.Current.Equals("WITH", StringComparison.OrdinalIgnoreCase)
                || (TableFunctions.Contains(words.Current) && sql[(words.Start + words.Current.Length)..].TrimStart() is ['(', ..]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Recognizes maintenance calls without consuming tokens from other statements.</summary>
    /// <param name="words">Cursor at the statement verb.</param>
    /// <returns>Whether the call belongs to maintenance.</returns>
    private static bool IsCheckpointCall(SqlWords words) =>
        words.Current.Equals("CALL", StringComparison.OrdinalIgnoreCase) && words.MoveNext()
        && (words.Current.Equals("checkpoint", StringComparison.OrdinalIgnoreCase) || words.Current.Equals("force_checkpoint", StringComparison.OrdinalIgnoreCase));
}
