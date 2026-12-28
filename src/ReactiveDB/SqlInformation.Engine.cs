// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds engine metadata to the statement snapshot.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Names exposed by the active schema.</summary>
    private static readonly SqlMetadata TableListing = new("name");

    /// <summary>All visible relations and their field descriptions.</summary>
    private static readonly SqlMetadata ExpandedListing = new("database schema name column_names column_types temporary");

    /// <summary>Runtime identity without version or source details.</summary>
    private static readonly SqlMetadata PlatformMetadata = new("platform");

    /// <summary>Safe execution observations.</summary>
    private static readonly SqlMetadata LogMetadata = new(
        "timestamp severity component message query_id session_id context_id row_count elapsed_ticks allocated_bytes peak_buffered_bytes spill_bytes");

    /// <summary>Session log counters.</summary>
    private static readonly SqlMetadata LogStatusMetadata = new("session_id capacity retained_events dropped_events sink_failures");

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

    /// <summary>Gets the names that dispatch to engine metadata sources.</summary>
    internal static IEnumerable<string> EngineFunctionNames => [.. EngineSources.Keys, "REACTIVEDB_FUNCTIONS"];

    /// <summary>Gets the connection-local catalog bindings captured for a discovery query.</summary>
    internal SqlAttachmentRoute? Discovery { get; init; }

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
        ["REACTIVEDB_INDEX_METHODS"] = static (info, _, statement, token) => IndexMethodsMetadata.Bind(info.IndexMethodsRows(token), statement, token),
        ["REACTIVEDB_DEPENDENCIES"] = static (info, _, statement, token) => DependenciesMetadata.Bind(info.DependenciesRows(token), statement, token),
        ["REACTIVEDB_SEQUENCES"] = static (info, _, statement, token) => SequencesMetadata.Bind(info.SequencesRows(token), statement, token),
        ["REACTIVEDB_PREPARED_STATEMENTS"] = static (_, owner, statement, token) => PreparedStatementsMetadata.Bind(PreparedStatementsRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_SETTINGS"] = static (_, owner, statement, token) => SettingsMetadata.Bind(SettingsRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_LOGS"] = static (_, owner, statement, token) => LogMetadata.Bind(owner!.Session.Log.Rows(token), statement, token),
        ["REACTIVEDB_LOG_STATUS"] = static (_, owner, statement, token) => LogStatusMetadata.Bind(owner!.Session.Log.Status(), statement, token),
        ["REACTIVEDB_VARIABLES"] = static (_, owner, statement, token) => VariablesMetadata.Bind(VariablesRows(owner!.Session, token), statement, token),
        ["REACTIVEDB_REJECTS"] = static (_, owner, statement, token) => RejectsMetadata.Bind(owner!.Session.Rejects.Rejects(token), statement, token),
        ["REACTIVEDB_REJECT_SCANS"] = static (_, owner, statement, token) => RejectScansMetadata.Bind(owner!.Session.Rejects.Scans(token), statement, token),
        ["REACTIVEDB_VERSION"] = static (_, _, statement, token) => VersionMetadata.Bind(VersionRows(token), statement, token),
        ["REACTIVEDB_KEYWORDS"] = static (_, _, statement, token) => KeywordsMetadata.Bind(KeywordsRows(token), statement, token),
        ["REACTIVEDB_TYPES"] = static (info, _, statement, token) => TypesMetadata.Bind(info.TypesRows(token), statement, token),
        ["REACTIVEDB_DATABASES"] = static (info, _, statement, token) => DatabasesMetadata.Bind(info.DatabasesRows(token), statement, token),
        ["REACTIVEDB_PRAGMA_DATABASE_LIST"] = static (info, _, statement, token) => DatabaseListMetadata.Bind(info.DatabaseListRows(token), statement, token),
        ["REACTIVEDB_PRAGMA_SHOW_TABLES"] = static (info, _, statement, token) => TableListing.Bind(info.TableNames(info.Discovery?.ListingSchema ?? Schema, includeTemporary: true), statement, token),
        ["REACTIVEDB_PRAGMA_SHOW_TABLES_EXPANDED"] = static (info, _, statement, token) => ExpandedListing.Bind(info.Discovery?.ExpandedTables(token) ?? info.AllTables(), statement, token),
        ["REACTIVEDB_PRAGMA_VERSION"] = static (_, _, statement, token) => VersionMetadata.Bind(VersionRows(token), statement, token),
        ["REACTIVEDB_PRAGMA_PLATFORM"] = static (_, _, statement, token) => PlatformMetadata.Bind([[System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier]], statement, token),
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
    private IEnumerable<(string Name, ITableState Entry, long Id)> Relations(CancellationToken token)
    {
        string[] names = [.. tables.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        for (var id = 0; id < names.Length; id++)
        {
            token.ThrowIfCancellationRequested();
            var name = names[id];
            yield return (name, tables[name], tables[name] is SqlTable table ? table.ObjectId : -(long)id - 1);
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
