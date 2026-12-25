// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Describes ReactiveDB functions, which are macros with one or more forms.</summary>
internal static class MacroText
{
    /// <summary>Type of a macro that returns rows.</summary>
    private const string TableMacro = "table_macro";

    /// <summary>Column holding parameter names.</summary>
    private const string ParametersField = "parameters";

    /// <summary>Column holding a function name.</summary>
    private const string NameField = "function_name";

    /// <summary>What the catalog does not store.</summary>
    private const string DefaultsNote = "Parameters may have default values, which the database does not list. Add them before you run this statement again.";

    /// <summary>Creates an explorer entry.</summary>
    /// <param name="row">Row of <c>reactivedb_functions()</c>, which describes one form.</param>
    /// <param name="database">Attached database, or null.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem Item(IReadOnlyDictionary<string, object?> row, string? database)
    {
        var arguments = Arguments(row);
        var isTable = IsTable(row);
        return new(CatalogKind.Routine, CatalogRow.Required(row, NameField), CatalogRow.Text(row, DraftRows.SchemaField), $"({arguments}){(isTable ? " returns rows" : null)}", database)
        {
            Subtype = isTable ? "TABLE MACRO" : null,
            Arguments = arguments,
        };
    }

    /// <summary>Describes a function. Its statement always contains every form, because one statement creates and one removes them all.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="rows">Every form.</param>
    /// <returns>The function, or null when it does not exist.</returns>
    internal static RoutineDetails? Read(CatalogItem item, List<IReadOnlyDictionary<string, object?>> rows)
    {
        var form = rows.Find(row => item.Arguments is null || Arguments(row) == item.Arguments);
        if (form is null)
        {
            return null;
        }

        var forms = rows.Count == 1 ? null : string.Create(CultureInfo.CurrentCulture, $"This function has {rows.Count:N0} forms, which are created and removed together. ");
        var parameters = Parameters(form);
        return new(Item(form, item.Database), parameters, IsTable(form) ? "rows" : null, null, Definition(rows), parameters.Count == 0 && forms is null ? null : $"{forms}{DefaultsNote}");
    }

    /// <summary>Reports whether a macro returns rows.</summary>
    /// <param name="row">One form.</param>
    /// <returns>Whether it is used in FROM.</returns>
    private static bool IsTable(IReadOnlyDictionary<string, object?> row) => CatalogRow.Text(row, "function_type") is TableMacro;

    /// <summary>Lists the parameters of one form.</summary>
    /// <param name="row">One form.</param>
    /// <returns>Parameters in order.</returns>
    private static List<ParameterModel> Parameters(IReadOnlyDictionary<string, object?> row)
    {
        var names = CatalogRow.Names(row, ParametersField);
        var types = CatalogRow.Names(row, "parameter_types");
        var parameters = new List<ParameterModel>(names.Length);
        for (var index = 0; index < names.Length; index++)
        {
            parameters.Add(new(names[index], index < types.Length ? types[index] : string.Empty, "IN"));
        }

        return parameters;
    }

    /// <summary>Writes the parameters of one form.</summary>
    /// <param name="row">One form.</param>
    /// <returns>Names with their types.</returns>
    private static string Arguments(IReadOnlyDictionary<string, object?> row)
    {
        var text = new StringBuilder();
        foreach (var parameter in Parameters(row))
        {
            _ = text.Append(text.Length == 0 ? null : ", ").Append(parameter.Name);
            _ = parameter.Type.Length == 0 ? text : text.Append(' ').Append(parameter.Type);
        }

        return text.ToString();
    }

    /// <summary>Writes the statement that creates every form.</summary>
    /// <param name="rows">Every form.</param>
    /// <returns>The statement.</returns>
    private static string Definition(List<IReadOnlyDictionary<string, object?>> rows)
    {
        var first = rows[0];
        var schema = CatalogRow.Text(first, DraftRows.SchemaField);
        var prefix = CatalogRow.Flag(first, "temporary") ? "CREATE TEMP MACRO " : "CREATE MACRO ";
        var name = CatalogRow.Required(first, NameField);
        var sql = new StringBuilder(prefix).Append(schema is null or NativeReader.MainSchema or NativeReader.TemporarySchema ? name : $"{schema}.{name}");
        var separator = string.Empty;
        foreach (var row in rows)
        {
            _ = sql.Append(separator).Append('(').Append(Arguments(row)).Append(") AS ").Append(IsTable(row) ? "TABLE " : null).Append(NativeReader.Clean(CatalogRow.Text(row, "macro_definition")));
            separator = ", ";
        }

        return sql.Append(';').ToString();
    }
}
