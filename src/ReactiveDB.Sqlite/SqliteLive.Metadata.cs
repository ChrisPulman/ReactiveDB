// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads live SQLite catalog metadata.</summary>
public static partial class SqliteLive
{
    /// <summary>Schema binding name.</summary>
    private const string CatalogSchema = "@schema";

    /// <summary>Table binding name.</summary>
    private const string CatalogTable = "@table";

    /// <summary>Lists attached databases in SQLite sequence order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Attached schema names, sequence numbers, and file paths.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SchemasAsync(
        RelationalDatabase database,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.ReadCatalogAsync(
            "SELECT seq AS sequence, name AS schema_name, file AS file_path FROM temp.pragma_database_list() ORDER BY seq",
            null,
            cancellationToken);
    }

    /// <summary>Lists views in an attached SQLite schema ordered by name.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>View names and SQL definitions.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ViewsAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            $"SELECT name AS view_name, sql AS definition FROM {Quote(schema)}.sqlite_schema WHERE type = 'view' ORDER BY name COLLATE BINARY",
            null,
            cancellationToken);
    }

    /// <summary>Lists triggers on a table or view ordered by name.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table or view name.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Trigger names, owning table names, and SQL definitions.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TriggersAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(tableName);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            $"SELECT name AS trigger_name, tbl_name AS table_name, sql AS definition FROM {Quote(schema)}.sqlite_schema WHERE type = 'trigger' "
            + "AND tbl_name = @table COLLATE NOCASE ORDER BY name COLLATE BINARY",
            new Dictionary<string, object?> { [CatalogTable] = tableName },
            cancellationToken);
    }

    /// <summary>Lists table options in an attached schema ordered by name.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Table names, types, column counts, and WITHOUT ROWID and STRICT flags.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TableOptionsAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT \"schema\" AS schema_name, name AS table_name, type AS table_type, ncol AS column_count, wr AS without_rowid, strict AS is_strict "
            + "FROM temp.pragma_table_list() WHERE \"schema\" = @schema COLLATE NOCASE ORDER BY name COLLATE BINARY",
            new Dictionary<string, object?> { [CatalogSchema] = schema },
            cancellationToken);
    }

    /// <summary>Lists foreign key violations for a table in deterministic order.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Violating row identifiers and referenced foreign keys.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CheckForeignKeysAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(tableName);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            "SELECT \"table\" AS table_name, \"rowid\" AS row_id, parent AS parent_table, fkid AS foreign_key_id "
            + "FROM temp.pragma_foreign_key_check(@table, @schema) ORDER BY \"table\" COLLATE BINARY, \"rowid\", fkid",
            new Dictionary<string, object?> { [CatalogTable] = tableName, [CatalogSchema] = schema },
            cancellationToken);
    }
}
