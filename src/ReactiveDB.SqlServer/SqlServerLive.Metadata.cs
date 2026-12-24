// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Provides live SQL Server metadata queries.</summary>
public static partial class SqlServerLive
{
    /// <summary>Schema binding name.</summary>
    private const string CatalogSchema = "@schema";

    /// <summary>Table binding name.</summary>
    private const string CatalogTable = "@table";

    /// <summary>Lists schemas ordered by name.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Schema metadata.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SchemasAsync(
        RelationalDatabase database,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.ReadCatalogAsync(
            "SELECT s.name AS schema_name FROM sys.schemas AS s ORDER BY s.name",
            null,
            cancellationToken);
    }

    /// <summary>Lists views and available definitions in a schema.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="schema">Literal schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>View metadata ordered by name.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ViewsAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            """
            SELECT s.name AS schema_name, v.name AS view_name, m.definition AS definition
            FROM sys.views AS v
            JOIN sys.schemas AS s ON s.schema_id = v.schema_id
            LEFT JOIN sys.sql_modules AS m ON m.object_id = v.object_id
            WHERE s.name = @schema
            ORDER BY v.name
            """,
            new Dictionary<string, object?> { [CatalogSchema] = schema },
            cancellationToken);
    }

    /// <summary>Lists triggers and available definitions for a table or view.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table or view name.</param>
    /// <param name="schema">Literal schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Trigger metadata ordered by name.</returns>
    /// <exception cref="ArgumentNullException">The database or an identifier is null.</exception>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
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
            """
            SELECT s.name AS schema_name, o.name AS table_name, tr.name AS trigger_name,
                   tr.is_disabled AS is_disabled, tr.is_instead_of_trigger AS is_instead_of_trigger,
                   m.definition AS definition
            FROM sys.triggers AS tr
            JOIN sys.objects AS o ON o.object_id = tr.parent_id
            JOIN sys.schemas AS s ON s.schema_id = o.schema_id
            LEFT JOIN sys.sql_modules AS m ON m.object_id = tr.object_id
            WHERE s.name = @schema AND o.name = @table AND o.type IN ('U', 'V')
            ORDER BY tr.name
            """,
            new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName },
            cancellationToken);
    }

    /// <summary>Lists indexes, including filter definitions, for a table or view.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table or view name.</param>
    /// <param name="schema">Literal schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>One metadata row per named index, ordered by name.</returns>
    /// <exception cref="ArgumentNullException">The database or an identifier is null.</exception>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexesAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(tableName);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            """
            SELECT s.name AS schema_name, o.name AS table_name, i.name AS index_name,
                   i.type_desc AS index_type, i.is_unique AS is_unique, i.is_primary_key AS is_primary_key,
                   i.is_unique_constraint AS is_unique_constraint, i.has_filter AS has_filter,
                   i.filter_definition AS filter_definition, i.is_disabled AS is_disabled
            FROM sys.indexes AS i
            JOIN sys.objects AS o ON o.object_id = i.object_id
            JOIN sys.schemas AS s ON s.schema_id = o.schema_id
            WHERE s.name = @schema AND o.name = @table AND o.type IN ('U', 'V')
              AND i.index_id > 0 AND i.name IS NOT NULL
            ORDER BY i.name
            """,
            new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName },
            cancellationToken);
    }

    /// <summary>Lists key and included columns for an index.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table or view name.</param>
    /// <param name="indexName">Literal index name.</param>
    /// <param name="schema">Literal schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Columns in key order followed by included columns.</returns>
    /// <exception cref="ArgumentNullException">The database or an identifier is null.</exception>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string indexName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(tableName);
        RelationalCatalog.Validate(indexName);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            """
            SELECT s.name AS schema_name, o.name AS table_name, i.name AS index_name,
                   c.name AS column_name, ic.index_column_id AS ordinal_position, ic.key_ordinal AS key_ordinal,
                   ic.is_descending_key AS is_descending, ic.is_included_column AS is_included, cc.definition AS expression
            FROM sys.indexes AS i
            JOIN sys.objects AS o ON o.object_id = i.object_id
            JOIN sys.schemas AS s ON s.schema_id = o.schema_id
            JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            LEFT JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            LEFT JOIN sys.computed_columns AS cc ON cc.object_id = ic.object_id AND cc.column_id = ic.column_id
            WHERE s.name = @schema AND o.name = @table AND i.name = @index AND o.type IN ('U', 'V')
            ORDER BY CASE WHEN ic.key_ordinal = 0 THEN 1 ELSE 0 END, ic.key_ordinal, ic.index_column_id
            """,
            new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName, ["@index"] = indexName },
            cancellationToken);
    }

    /// <summary>Lists foreign key column pairs and referential actions for a table.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="schema">Literal schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Foreign keys ordered by constraint and column ordinal.</returns>
    /// <exception cref="ArgumentNullException">The database or an identifier is null.</exception>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ForeignKeysAsync(
        RelationalDatabase database,
        string tableName,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(tableName);
        RelationalCatalog.Validate(schema);
        return database.ReadCatalogAsync(
            """
            SELECT fk.name AS constraint_name, ps.name AS schema_name, p.name AS table_name,
                   pc.name AS column_name, rs.name AS referenced_schema, r.name AS referenced_table,
                   rc.name AS referenced_column, fkc.constraint_column_id AS ordinal_position,
                   fk.update_referential_action_desc AS on_update, fk.delete_referential_action_desc AS on_delete,
                   fk.is_disabled AS is_disabled
            FROM sys.foreign_keys AS fk
            JOIN sys.foreign_key_columns AS fkc ON fkc.constraint_object_id = fk.object_id
            JOIN sys.tables AS p ON p.object_id = fk.parent_object_id
            JOIN sys.schemas AS ps ON ps.schema_id = p.schema_id
            JOIN sys.columns AS pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
            JOIN sys.tables AS r ON r.object_id = fk.referenced_object_id
            JOIN sys.schemas AS rs ON rs.schema_id = r.schema_id
            JOIN sys.columns AS rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
            WHERE ps.name = @schema AND p.name = @table
            ORDER BY fk.name, fkc.constraint_column_id
            """,
            new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName },
            cancellationToken);
    }
}
