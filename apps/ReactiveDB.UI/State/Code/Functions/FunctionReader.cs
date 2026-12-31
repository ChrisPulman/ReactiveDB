// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Reads the functions that a source lists in its catalog.</summary>
internal static class FunctionReader
{
    /// <summary>Category of listed functions without a better one.</summary>
    private const string Others = "Other functions";

    /// <summary>Query for ReactiveDB. Functions of loaded extensions serve the application and are not proposed.</summary>
    private const string Native = """
        SELECT function_name, function_type, return_type, parameters, parameter_types, varargs, macro_definition
        FROM reactivedb_functions() WHERE internal OR function_type IN ('macro', 'table_macro') ORDER BY function_name, function_oid
        """;

    /// <summary>Query for PostgreSQL. Functions of the server's own machinery cannot be called.</summary>
    private const string PostgreSql = """
        SELECT p.proname, CASE WHEN n.nspname <> 'pg_catalog' THEN 'own' WHEN p.proretset THEN 'table' WHEN p.prokind = 'a' THEN 'aggregate' WHEN p.prokind = 'w' THEN 'window' ELSE '' END,
          coalesce(pg_get_function_result(p.oid), ''), pg_get_function_arguments(p.oid), coalesce(obj_description(p.oid, 'pg_proc'), '')
        FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
        WHERE n.nspname <> 'information_schema' AND p.prorettype NOT IN ('internal'::regtype, 'trigger'::regtype, 'cstring'::regtype)
          AND NOT ('internal'::regtype = ANY (p.proargtypes)) AND NOT ('cstring'::regtype = ANY (p.proargtypes))
          AND coalesce(obj_description(p.oid, 'pg_proc'), '') NOT LIKE 'implementation of %'
        ORDER BY p.proname, p.pronargs
        """;

    /// <summary>Query for SQLite.</summary>
    private const string Sqlite = """
        SELECT DISTINCT name, CASE type WHEN 'a' THEN 'aggregate' WHEN 'w' THEN 'aggregate' ELSE '' END, '',
          CASE narg WHEN 0 THEN '' WHEN 1 THEN 'value' WHEN 2 THEN 'value1, value2' WHEN 3 THEN 'value1, value2, value3' ELSE '...' END, ''
        FROM pragma_function_list WHERE name GLOB '[a-z]*' ORDER BY name, narg
        """;

    /// <summary>Query for MySQL and MariaDB.</summary>
    private const string MySql = """
        SELECT r.routine_name, 'own', coalesce(r.data_type, ''),
          coalesce((SELECT group_concat(p.parameter_name ORDER BY p.ordinal_position SEPARATOR ', ') FROM information_schema.parameters p
            WHERE p.specific_schema = r.routine_schema AND p.specific_name = r.specific_name AND p.ordinal_position > 0), ''), coalesce(r.routine_comment, '')
        FROM information_schema.routines r WHERE r.routine_schema = DATABASE() ORDER BY r.routine_name
        """;

    /// <summary>Query for SQL Server.</summary>
    private const string SqlServer = """
        SELECT o.name, 'own', '',
          coalesce((SELECT string_agg(p.name, ', ') WITHIN GROUP (ORDER BY p.parameter_id) FROM sys.parameters p WHERE p.object_id = o.object_id AND p.parameter_id > 0), ''), ''
        FROM sys.objects o WHERE o.type IN ('FN', 'IF', 'TF', 'FS', 'FT', 'AF', 'P') AND o.is_ms_shipped = 0 ORDER BY o.name
        """;

    /// <summary>Reads the functions of a source and joins them with the embedded descriptions.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The functions.</returns>
    internal static async ValueTask<CodeFunctions> ReadAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var language = CodeSyntax.For(session).Language;
        var functions = FunctionList.For(language);
        var sql = language switch
        {
            CodeLanguage.Native => Native,
            CodeLanguage.PostgreSql => PostgreSql,
            CodeLanguage.Sqlite => Sqlite,
            CodeLanguage.MySql => MySql,
            CodeLanguage.SqlServer => SqlServer,
            _ => null,
        };
        if (sql is null)
        {
            return new(functions);
        }

        var result = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        if (result.Rows is { } rows)
        {
            await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                functions.Add(language is CodeLanguage.Native ? ReadNative(row) : ReadServer(row));
            }
        }

        return new(functions);
    }

    /// <summary>Reads a value as text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text.</returns>
    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Selects the group of a function.</summary>
    /// <param name="kind">Kind in the catalog.</param>
    /// <returns>The category.</returns>
    private static string Category(string kind) => kind switch
    {
        "macro" or "table_macro" or "own" => CodeFunction.Own,
        "table" => CodeFunction.Tables,
        "aggregate" => "Aggregate",
        "window" => "Window",
        _ => Others,
    };

    /// <summary>Reads a function of a server or SQLite.</summary>
    /// <param name="row">Name, kind, result, arguments and description.</param>
    /// <returns>The function.</returns>
    private static CodeFunction ReadServer(object?[] row)
    {
        const int arguments = 3;
        var name = Text(row[0]);
        var result = Text(row[1 + 1]);
        return new(name, Category(Text(row[1])), [$"{name}({Text(row[arguments])}){(result.Length == 0 ? string.Empty : $" -> {result}")}"], Text(row[arguments + 1]), string.Empty);
    }

    /// <summary>Reads a function of ReactiveDB.</summary>
    /// <param name="row">Name, kind, result, names and types of the parameters, type of further arguments and definition of a macro.</param>
    /// <returns>The function.</returns>
    private static CodeFunction ReadNative(object?[] row)
    {
        const int parameters = 3;
        const int more = 5;
        const int macro = 6;
        var name = Text(row[0]);
        var texts = new List<string>();
        var types = Values(row[parameters + 1]);
        foreach (var parameter in Values(row[parameters]))
        {
            texts.Add(texts.Count < types.Count && types[texts.Count] is not "ANY" ? $"{parameter} {types[texts.Count]}" : parameter);
        }

        if (row[more] is not null)
        {
            texts.Add("...");
        }

        var result = row[1 + 1] is { } type ? $" -> {type}" : string.Empty;
        return new(name, Category(Text(row[1])), [$"{name}({string.Join(", ", texts)}){result}"], row[macro] is { } definition ? $"Macro: {definition}" : string.Empty, string.Empty);
    }

    /// <summary>Reads a list of texts.</summary>
    /// <param name="value">List, or null.</param>
    /// <returns>The texts.</returns>
    private static List<string> Values(object? value)
    {
        var values = new List<string>();
        if (value is string or not IEnumerable)
        {
            return values;
        }

        foreach (var item in (IEnumerable)value)
        {
            values.Add(Text(item));
        }

        return values;
    }
}
