// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Writes the statements that select the schema in which an editor searches names.</summary>
internal static class EditorScope
{
    /// <summary>Words of statements that select, create or remove a schema, or undo that.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Words = NativeWords.Lookup("USE", "SEARCH_PATH", "SCHEMA", "DATABASE", "RESET", "DISCARD", "ROLLBACK", "ABORT");

    /// <summary>Reports whether an editor can select a schema.</summary>
    /// <param name="language">Language of the source.</param>
    /// <returns>Whether the source keeps a schema for each connection.</returns>
    internal static bool IsSupported(CodeLanguage language) => language is CodeLanguage.Native or CodeLanguage.PostgreSql or CodeLanguage.MySql;

    /// <summary>Writes the statement that selects a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="language">Language of the source.</param>
    /// <param name="schema">Schema or database.</param>
    /// <returns>The statement.</returns>
    internal static string Use(IDataSession session, CodeLanguage language, CatalogItem schema)
    {
        const string shared = "public";
        var name = session.Dialect.Declared(schema.Name);
        return language switch
        {
            CodeLanguage.PostgreSql => schema.Name == shared ? $"SET search_path TO {name}" : $"SET search_path TO {name}, {shared}",

            // Without the name of the primary database the schema would be searched in the attached database that is selected.
            CodeLanguage.Native => $"USE {(schema.Database is { } database ? session.Dialect.Declared(database) : NativeScope.PrimaryCatalog)}.{name}",
            _ => $"USE {name}",
        };
    }

    /// <summary>Writes the query that reads the selected schema.</summary>
    /// <param name="language">Language of the source.</param>
    /// <returns>The query, or null when the source is asked in another way.</returns>
    internal static string? Current(CodeLanguage language) => language switch
    {
        CodeLanguage.PostgreSql => "SELECT current_schema()",
        CodeLanguage.MySql => "SELECT DATABASE()",
        CodeLanguage.SqlServer => "SELECT SCHEMA_NAME()",
        _ => null,
    };

    /// <summary>Reports whether a script can select another schema.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Whether the selected schema must be read again.</returns>
    internal static bool Changes(CodeSyntax syntax, string sql)
    {
        var scanner = new CodeScanner(syntax, sql);
        while (scanner.MoveNext())
        {
            // A function of PostgreSQL receives the setting as text.
            var token = scanner.Current;
            if (token.Kind is not (CodeTokenKind.Comment or CodeTokenKind.Name) && Words.Contains(token.In(sql).Trim("'")))
            {
                return true;
            }
        }

        return false;
    }
}
