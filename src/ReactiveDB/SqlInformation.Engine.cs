// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds engine metadata to the statement snapshot.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Table metadata in publication order.</summary>
    private static readonly SqlMetadata NativeTables = new(
        "database_name database_oid schema_name schema_oid table_name table_oid comment tags internal temporary has_primary_key estimated_size "
        + "column_count index_count check_constraint_count sql");

    /// <summary>Column metadata with zero-based ordinals.</summary>
    private static readonly SqlMetadata NativeFields = new(
        "database_name database_oid schema_name schema_oid table_name table_oid column_name column_index comment internal column_default is_nullable data_type data_type_id "
        + "character_maximum_length numeric_precision numeric_precision_radix numeric_scale");

    /// <summary>Read-only catalog entry points using the current capture and connection.</summary>
    private static readonly Dictionary<string, Func<SqlInformation, SqlConnectionRandom?, Match, CancellationToken, SqlResult>> EngineSources = CreateEngineSources();

    /// <summary>Creates deferred binders without evaluating source definitions during initialization.</summary>
    /// <returns>Catalog function registry.</returns>
    private static Dictionary<string, Func<SqlInformation, SqlConnectionRandom?, Match, CancellationToken, SqlResult>> CreateEngineSources() => new(StringComparer.Ordinal)
    {
        ["REACTIVEDB_TABLES"] = static (info, _, statement, token) => NativeTables.Bind(info.NativeRows(false, RequestedName(statement), token), statement, token),
        ["REACTIVEDB_COLUMNS"] = static (info, _, statement, token) => NativeFields.Bind(info.NativeRows(true, RequestedName(statement), token), statement, token),
        ["REACTIVEDB_SCHEMAS"] = static (info, _, statement, token) => SchemasMetadata.Bind(info.SchemasRows(token), statement, token),
        ["REACTIVEDB_VIEWS"] = static (info, _, statement, token) => ViewsMetadata.Bind(info.ViewsRows(token), statement, token),
        ["REACTIVEDB_CONSTRAINTS"] = static (info, _, statement, token) => ConstraintsMetadata.Bind(info.ConstraintsRows(token), statement, token),
        ["REACTIVEDB_INDEXES"] = static (info, _, statement, token) => IndexesMetadata.Bind(info.IndexesRows(token), statement, token),
        ["REACTIVEDB_DEPENDENCIES"] = static (info, _, statement, token) => DependenciesMetadata.Bind(info.DependenciesRows(token), statement, token),
        ["REACTIVEDB_SEQUENCES"] = static (info, _, statement, token) => SequencesMetadata.Bind(info.SequencesRows(token), statement, token),
        ["REACTIVEDB_FUNCTIONS"] = static (info, _, statement, token) => FunctionsMetadata.Bind(info.FunctionsRows(token), statement, token),
        ["REACTIVEDB_PREPARED_STATEMENTS"] = static (_, owner, statement, token) => PreparedStatementsMetadata.Bind(PreparedStatementsRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_SETTINGS"] = static (_, owner, statement, token) => SettingsMetadata.Bind(SettingsRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_VARIABLES"] = static (_, owner, statement, token) => VariablesMetadata.Bind(VariablesRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_VERSION"] = static (_, _, statement, token) => VersionMetadata.Bind(VersionRows(token), statement, token),
        ["REACTIVEDB_KEYWORDS"] = static (_, _, statement, token) => KeywordsMetadata.Bind(KeywordsRows(token), statement, token),
        ["REACTIVEDB_TYPES"] = static (_, _, statement, token) => TypesMetadata.Bind(TypesRows(token), statement, token),
        ["REACTIVEDB_DATABASES"] = static (_, _, statement, token) => DatabasesMetadata.Bind(DatabasesRows(token), statement, token),
    };

    /// <summary>Binds a catalog query before scanning metadata, including empty relations.</summary>
    /// <param name="name">Normalized source name.</param>
    /// <param name="statement">Selection.</param>
    /// <param name="catalog">Captured services.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Bound metadata query.</returns>
    private SqlResult BindEngine(string name, Match statement, in SqlCatalog catalog, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return EngineSources[name](this, catalog.Random, statement, token);
    }

    /// <summary>Enumerates the same object identifiers for every catalog relation.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Ordinally sorted catalog entries.</returns>
    private IEnumerable<(string Name, ITableState Entry, int Id)> Relations(CancellationToken token)
    {
        string[] names = [.. tables.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        for (var id = 0; id < names.Length; id++)
        {
            token.ThrowIfCancellationRequested();
            var name = names[id];
            yield return (name, tables[name], id);
        }
    }

    /// <summary>Resolves a snapshot-local schema identifier.</summary>
    /// <param name="schema">Schema name.</param>
    /// <returns>Built-in or sorted user schema ordinal.</returns>
    private int SchemaId(string schema)
    {
        const int firstUserSchema = 3;
        if (schema.Equals(Schema, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        var id = firstUserSchema;
        foreach (var candidate in definitions.Schemas)
        {
            if (StringComparer.Ordinal.Compare(candidate, schema) < 0)
            {
                id++;
            }
        }

        return id;
    }
}
