// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Entry = System.Collections.Generic.KeyValuePair<string, ReactiveDB.ITableState>;

namespace ReactiveDB;

/// <summary>Exposes a read-only snapshot of catalog definitions without scanning data rows.</summary>
/// <param name="source">Qualified relation name.</param>
/// <param name="tables">Visible tables and views.</param>
/// <param name="sequences">Visible counters.</param>
/// <param name="definitions">Visible user schemas.</param>
internal sealed partial class SqlInformation(
    string source,
    ImmutableDictionary<string, ITableState> tables,
    ImmutableDictionary<string, SqlSequence> sequences,
    SqlDefinitions definitions) : ISqlSource
{
    /// <summary>Single embedded catalog name.</summary>
    internal const string Catalog = "reactivedb";

    /// <summary>Schema used for user-defined relations.</summary>
    internal const string Schema = "main";

    /// <summary>Affirmative SQL metadata flag.</summary>
    internal const string Yes = "YES";

    /// <summary>Negative SQL metadata flag.</summary>
    internal const string No = "NO";

    /// <summary>Prefix shared by relation descriptions.</summary>
    internal const string Relation = "table_catalog table_schema table_name";

    /// <summary>Table and view attributes.</summary>
    private static readonly Dictionary<string, Func<Entry, object?>> Tables = new()
    {
        ["table_catalog"] = static _ => Catalog,
        ["table_schema"] = static pair => SqlSchemaNames.Present(pair.Key).Schema,
        ["table_name"] = static pair => SqlSchemaNames.Present(pair.Key).Name,
        ["table_type"] = TableType,
        ["self_referencing_column_name"] = static _ => null,
        ["reference_generation"] = static _ => null,
        ["user_defined_type_catalog"] = static _ => null,
        ["user_defined_type_schema"] = static _ => null,
        ["user_defined_type_name"] = static _ => null,
        ["is_insertable_into"] = static pair => pair.Value.CanInsert ? Yes : No,
        ["is_typed"] = static _ => No,
        ["commit_action"] = static _ => null,
    };

    /// <summary>Exact table-name filters can probe the captured catalog directly.</summary>
    private static readonly Regex TableFilter = new(
        @"\A\s*(?:\w+\.)?table_name\s*=\s*'(?<name>\w+)'\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Declared fields in ordinal order.</summary>
    private static readonly SqlMetadata Columns = new(
        Relation + " column_name ordinal_position column_default is_nullable data_type character_maximum_length character_octet_length"
        + " numeric_precision numeric_precision_radix numeric_scale datetime_precision is_generated generation_expression");

    /// <summary>Persisted view definitions.</summary>
    private static readonly SqlMetadata Views = new($"{Relation} view_definition check_option is_updatable is_insertable_into");

    /// <summary>Visible SQL namespaces.</summary>
    private static readonly SqlMetadata Schemata = new(
        "catalog_name schema_name schema_owner default_character_set_catalog default_character_set_schema default_character_set_name sql_path");

    /// <summary>SQL character encoding and comparison rules.</summary>
    private static readonly SqlMetadata Characters = new(
        "character_set_catalog character_set_schema character_set_name character_repertoire form_of_use default_collate_catalog default_collate_schema default_collate_name");

    /// <summary>Counter definitions and current values.</summary>
    private static readonly SqlMetadata Sequences = new(
        "sequence_catalog sequence_schema sequence_name data_type numeric_precision numeric_precision_radix numeric_scale start_value minimum_value maximum_value increment cycle_option last_value");

    /// <inheritdoc/>
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        if (!source.StartsWith("information_schema.", StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"No active recursive relation named '{SqlQuotedNames.Decode(source)}'.");
        }

        var name = source[(source.IndexOf('.') + 1)..].ToUpperInvariant();
        if (name == "REACTIVEDB_FUNCTIONS")
        {
            return FunctionsMetadata.Bind(FunctionsRows(catalog.Bindings, cancellationToken), statement, cancellationToken);
        }

        if (name is "PRAGMA_DATABASE_SIZE" or "PRAGMA_METADATA_INFO" or "STORAGE_BYTES")
        {
            return StorageReport(name, statement, cancellationToken);
        }

        return name.StartsWith("REACTIVEDB_", StringComparison.Ordinal)
            ? BindEngine(name, statement, catalog, cancellationToken)
            : name switch
        {
            "TABLES" => SqlExtensions.Bind(Entries(statement).ToAsyncEnumerable(), statement, Tables, cancellationToken),
            "COLUMNS" => Columns.Bind(ColumnRows(statement), statement, cancellationToken),
            "VIEWS" => Views.Bind(ViewRows(statement), statement, cancellationToken),
            "SCHEMATA" => Schemata.Bind(SchemaRows(definitions), statement, cancellationToken),
            "CHARACTER_SETS" => Characters.Bind([[null, null, "UTF8", "UCS", "UTF8", Catalog, Schema, "ucs_basic"]], statement, cancellationToken),
            "SEQUENCES" => Sequences.Bind(SequenceRows(), statement, cancellationToken),
            _ => SqlConstraintMetadata.Query(name, tables, statement, cancellationToken),
        };
    }

    /// <summary>Lists relations without reading table contents or running view queries.</summary>
    /// <returns>One row per relation in catalog name order.</returns>
    internal IEnumerable<object?[]> AllTables()
    {
        string[] names = [.. tables.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        foreach (var name in names)
        {
            var entry = tables[name];
            var columns = SqlQuotedNames.Decode([.. entry.ColumnNames]);
            var layout = (entry as SqlTable)?.Layout;
            var declared = (entry as SqlView)?.DeclaredTypes(key => tables.GetValueOrDefault(key));
            var types = new string?[columns.Length];
            for (var index = 0; index < columns.Length; index++)
            {
                types[index] = CatalogType(layout?.Columns[index], declared, index).Name;
            }

            var (schema, table) = SqlSchemaNames.Present(name);
            yield return [Catalog, schema, table, Array.AsReadOnly(columns), Array.AsReadOnly(types), SqlSchemaNames.IsTemporary(name)];
        }
    }

    /// <summary>Tests whether a schema exists.</summary>
    /// <param name="schema">Schema name.</param>
    /// <returns>Whether the schema is <c>main</c> or a user schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool HasSchema(string schema) => definitions.HasSchema(SqlQuotedNames.Encode(schema)) || definitions.HasSchema(schema);

    /// <summary>Lists relation names in a schema without interpreting identifier contents as SQL.</summary>
    /// <param name="schema">Decoded schema name.</param>
    /// <param name="includeTemporary">Whether to include temporary relations in the unqualified listing.</param>
    /// <returns>Names ordered by their stored spelling.</returns>
    internal IEnumerable<object?[]> TableNames(string schema, bool includeTemporary = false)
    {
        var names = new List<string>();
        foreach (var key in tables.Keys)
        {
            var parts = SqlSchemaNames.Present(key);
            if (parts.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase) || (includeTemporary && SqlSchemaNames.IsTemporary(key)))
            {
                names.Add(parts.Name);
            }
        }

        names.Sort(StringComparer.Ordinal);
        foreach (var name in names)
        {
            yield return [name];
        }
    }

    /// <summary>Describes how the values of a column are generated.</summary>
    /// <param name="column">Declared column, or null when the relation is not an SQL table.</param>
    /// <returns>Whether they always are, and the expression as it was written.</returns>
    private static (string Generated, string? Expression) Generation(SqlColumn? column) =>
        column?.GeneratedExpression is { } expression ? ("ALWAYS", SqlQuotedNames.Restore(expression)) : ("NEVER", null);

    /// <summary>Extracts a simple table name equality when sampling cannot change its meaning.</summary>
    /// <param name="statement">Catalog selection.</param>
    /// <returns>Requested name or null for a full scan.</returns>
    private static string? RequestedName(Match statement)
    {
        var filter = statement.Groups["filter"];
        return filter.Success && !SqlSampling.Requested(statement) && TableFilter.Match(filter.Value).Groups["name"] is { Success: true } name
            ? name.Value
            : null;
    }

    /// <summary>Describes the kind of a relation.</summary>
    /// <param name="pair">Catalog entry.</param>
    /// <returns>SQL table type.</returns>
    private static string TableType(Entry pair)
    {
        if (pair.Value is SqlView)
        {
            return "VIEW";
        }

        return SqlSchemaNames.IsTemporary(pair.Key) ? "LOCAL TEMPORARY" : "BASE TABLE";
    }

    /// <summary>Lists the active namespaces.</summary>
    /// <param name="definitions">User schemas.</param>
    /// <returns>Schema descriptions.</returns>
    private static IEnumerable<object?[]> SchemaRows(SqlDefinitions definitions)
    {
        var permissions = SqlPermissionContext.Current;
        if (permissions is null || permissions.Policy.Allows(permissions.Principal, SqlSecurityObjectKind.Schema, Schema, SqlPrivilege.Usage))
        {
            yield return [Catalog, Schema, null, null, null, null, null];
        }

        yield return [Catalog, "information_schema", null, null, null, null, null];
        foreach (var schema in definitions.Schemas)
        {
            yield return [Catalog, SqlQuotedNames.Decode(schema), null, null, null, null, null];
        }
    }

    /// <summary>Restricts work to the requested table when the predicate is a single name equality.</summary>
    /// <param name="statement">Catalog selection.</param>
    /// <returns>Candidate definitions for ordinary SQL filtering.</returns>
    private IEnumerable<Entry> Entries(Match statement)
    {
        if (RequestedName(statement) is { } name)
        {
            foreach (var schema in definitions.Schemas.Union([Schema, SqlSchemaNames.Temporary]))
            {
                if (tables.TryGetKey(SqlSchemaNames.Key(schema, name), out var stored)
                    || tables.TryGetKey(SqlSchemaNames.Key(schema, SqlQuotedNames.Encode(name)), out stored))
                {
                    yield return new(stored, tables[stored]);
                }
            }

            yield break;
        }

        foreach (var entry in tables)
        {
            yield return entry;
        }
    }

    /// <summary>Reads stored types and exposed mappings in declaration order.</summary>
    /// <param name="statement">Catalog selection.</param>
    /// <returns>One record per exposed column.</returns>
    private IEnumerable<object?[]> ColumnRows(Match statement)
    {
        foreach (var (name, entry) in Entries(statement))
        {
            var (schema, table) = SqlSchemaNames.Present(name);
            var layout = (entry as SqlTable)?.Layout;
            var types = (entry as SqlView)?.DeclaredTypes(name => tables.GetValueOrDefault(name));
            var ordinal = 0;
            foreach (var field in entry.ColumnNames)
            {
                var column = layout?.Columns[ordinal];
                var type = CatalogType(column, types, ordinal);
                var (generated, expression) = Generation(column);
                var required = column is not null && (column.Required || layout!.KeyColumns.Contains(field));
                ordinal++;
                yield return
                [
                    Catalog, schema, table, SqlQuotedNames.Decode(field), ordinal, column?.DefaultLiteral, required ? No : Yes, type.Name, null, null,
                    type.Precision, type.Radix, type.Scale, type.TimePrecision, generated, expression,
                ];
            }
        }
    }

    /// <summary>Returns the stored SQL without expanding or evaluating a view.</summary>
    /// <param name="statement">Catalog selection.</param>
    /// <returns>View definitions.</returns>
    private IEnumerable<object?[]> ViewRows(Match statement)
    {
        foreach (var (name, entry) in Entries(statement))
        {
            if (entry is not SqlView view)
            {
                continue;
            }

            var (schema, table) = SqlSchemaNames.Present(name);
            yield return [Catalog, schema, table, SqlQuotedNames.Restore(view.Definition, true), "NONE", No, No];
        }
    }

    /// <summary>Describes counters without allocating any values.</summary>
    /// <returns>Visible sequence definitions.</returns>
    private IEnumerable<object?[]> SequenceRows()
    {
        const int bits = sizeof(long) * 8;
        const int radix = 2;
        foreach (var (name, value) in sequences)
        {
            yield return [Catalog, Schema, name, "BIGINT", bits, radix, 0, value.Start, value.Minimum, value.Maximum, value.Step, value.Cycle ? Yes : No, value.Current];
        }
    }
}
