// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Spells the scripts that several adapters share for SQL Server, which has other words for the same work.</summary>
internal static partial class ServerSql
{
    /// <summary>Names a thousand numbers.</summary>
    internal const string Numbers = "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000)";

    /// <summary>Character around texts.</summary>
    private const char Quote = '\'';

    /// <summary>Shared words and those of SQL Server. Longer ones come before their parts.</summary>
    private static readonly (string Shared, string Server)[] Words =
    [
        ("BEGIN;", "BEGIN TRANSACTION;"),
        (Numbers, "WITH n(i) AS (SELECT TOP (1000) CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS bigint) FROM sys.all_columns)"),
        ("CREATE TEMPORARY TABLE scratch", "CREATE TABLE #scratch"),
        ("INTO scratch", "INTO #scratch"),
        ("FROM scratch", "FROM #scratch"),
        ("BOOLEAN", "bit"),
        ("TIMESTAMP", "datetime2(6)"),
        (" ADD COLUMN ", " ADD "),

        // LEN does not count the spaces at the end.
        (" length(", " DATALENGTH("),
    ];

    /// <summary>Gets the pattern of an answer.</summary>
    [GeneratedRegex(@"\b(true|false)\b", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Answers { get; }

    /// <summary>Gets the pattern of a statement that has to be the first one of its batch.</summary>
    [GeneratedRegex(@"(?<=^|;)(?<space>\s*)(?<view>CREATE VIEW (?:[^';]|'[^']*')*)", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Views { get; }

    /// <summary>Spells a script.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="sql">Script in the words of the other adapters.</param>
    /// <returns>The script for the adapter.</returns>
    internal static string For(string adapter, string sql)
    {
        if (adapter is not Servers.SqlServer)
        {
            return sql;
        }

        if (sql is "BEGIN")
        {
            return "BEGIN TRANSACTION";
        }

        var parts = sql.Split(Quote);
        for (var index = 0; index < parts.Length; index += 1 + 1)
        {
            // Every other part is a text and stays as it is.
            foreach (var (shared, server) in Words)
            {
                parts[index] = parts[index].Replace(shared, server, StringComparison.Ordinal);
            }

            parts[index] = Answers.Replace(parts[index], static match => match.ValueSpan is "true" or "TRUE" ? "1" : "0");
            if (index + 1 < parts.Length && !Ascii.IsValid(parts[index + 1]))
            {
                // Without the N, letters outside the code page of the database are lost.
                parts[index] += "N";
            }
        }

        return Views.Replace(string.Join(Quote, parts), static match => $"{match.Groups["space"].Value}EXEC(N'{match.Groups["view"].Value.Replace("'", "''", StringComparison.Ordinal)}')");
    }

    /// <summary>Writes the statements that delete a database of SQL Server while connections are open. Another connection can take its only place before the deletion, so they are repeated.</summary>
    /// <param name="database">Name of the database.</param>
    /// <returns>The script.</returns>
    internal static string RemoveDatabase(string database)
    {
        var name = $"[{database.Replace("]", "]]", StringComparison.Ordinal)}]";
        return $"""
            DECLARE @left int = 100, @end nvarchar(max);
            WHILE @left > 0
            BEGIN
              BEGIN TRY
                SELECT @end = STRING_AGG(CONCAT(N'KILL ', session_id), N';') FROM sys.dm_exec_sessions WHERE database_id = DB_ID(N'{database}') AND session_id <> @@SPID;
                EXEC(@end);
                ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE {name};
                SET @left = 0;
              END TRY
              BEGIN CATCH SET @left -= 1; IF @left = 0 THROW; WAITFOR DELAY '00:00:00.100' END CATCH
            END
            """;
    }

    /// <summary>Writes the statement that keeps the rows of a query in a new table.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="table">New table.</param>
    /// <param name="names">Common table expressions of the query, or an empty text.</param>
    /// <param name="columns">Columns of the query.</param>
    /// <param name="rest">Query after its columns.</param>
    /// <returns>The statement.</returns>
    internal static string Keep(string adapter, string table, string names, string columns, string rest) => adapter is Servers.SqlServer
        ? For(adapter, $"{names} SELECT {columns} INTO {table} {rest}")
        : $"CREATE TABLE {table} AS {names} SELECT {columns} {rest}";
}
