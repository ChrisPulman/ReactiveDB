// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Threading;

namespace ReactiveDB;

/// <summary>Provides live MySQL catalog discovery and table reads.</summary>
public static partial class MySqlLive
{
    /// <summary>Schema selection using the connection's current database when unspecified.</summary>
    private const string MetadataSchema = " = COALESCE(@schema, DATABASE())";

    /// <summary>Lists visible databases in schema name order.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Schema names, character sets and collations.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SchemasAsync(
        RelationalDatabase database,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        const string sql = "SELECT SCHEMA_NAME AS schema_name, DEFAULT_CHARACTER_SET_NAME AS default_character_set_name, "
            + "DEFAULT_COLLATION_NAME AS default_collation_name FROM information_schema.SCHEMATA ORDER BY SCHEMA_NAME";
        return database.ReadCatalogAsync(sql, null, cancellationToken);
    }

    /// <summary>Lists views in the selected or current database.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered view definitions and properties.</returns>
    /// <exception cref="ArgumentException">A supplied schema is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ViewsAsync(
        RelationalDatabase database,
        string? schema,
        CancellationToken cancellationToken)
    {
        ValidateMetadataSchema(database, schema);
        const string sql = "SELECT TABLE_SCHEMA AS table_schema, TABLE_NAME AS table_name, VIEW_DEFINITION AS view_definition, "
            + "CHECK_OPTION AS check_option, IS_UPDATABLE AS is_updatable, DEFINER AS definer, SECURITY_TYPE AS security_type "
            + "FROM information_schema.VIEWS WHERE TABLE_SCHEMA" + MetadataSchema + " ORDER BY TABLE_SCHEMA, TABLE_NAME";
        return database.ReadCatalogAsync(sql, MetadataParameters(schema), cancellationToken);
    }

    /// <summary>Lists triggers on a table in the selected or current database.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered trigger definitions and properties.</returns>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TriggersAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ValidateMetadataTable(database, tableName, schema);
        const string sql = "SELECT TRIGGER_SCHEMA AS trigger_schema, TRIGGER_NAME AS trigger_name, EVENT_OBJECT_SCHEMA AS table_schema, "
            + "EVENT_OBJECT_TABLE AS table_name, EVENT_MANIPULATION AS event_manipulation, ACTION_TIMING AS action_timing, "
            + "ACTION_ORIENTATION AS action_orientation, ACTION_STATEMENT AS action_statement, ACTION_ORDER AS action_order "
            + "FROM information_schema.TRIGGERS WHERE EVENT_OBJECT_SCHEMA" + MetadataSchema
            + " AND EVENT_OBJECT_TABLE = @table ORDER BY TRIGGER_SCHEMA, TRIGGER_NAME";
        return database.ReadCatalogAsync(sql, MetadataParameters(schema, tableName), cancellationToken);
    }

    /// <summary>Lists one row per index on a table, including visibility.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered index metadata.</returns>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexesAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ValidateMetadataTable(database, tableName, schema);
        const string sql = "SELECT TABLE_SCHEMA AS table_schema, TABLE_NAME AS table_name, INDEX_NAME AS index_name, "
            + "NON_UNIQUE AS non_unique, INDEX_TYPE AS index_type, IS_VISIBLE AS is_visible, INDEX_COMMENT AS index_comment "
            + "FROM information_schema.STATISTICS WHERE TABLE_SCHEMA" + MetadataSchema
            + " AND TABLE_NAME = @table AND SEQ_IN_INDEX = 1 ORDER BY INDEX_NAME";
        return database.ReadCatalogAsync(sql, MetadataParameters(schema, tableName), cancellationToken);
    }

    /// <summary>Lists ordered index parts, including functional expressions.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="indexName">Unqualified index name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Index key parts in ordinal order.</returns>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IndexColumnsAsync(
        RelationalDatabase database,
        string tableName,
        string indexName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ValidateMetadataTable(database, tableName, schema);
        RelationalCatalog.Validate(indexName);
        const string sql = "SELECT TABLE_SCHEMA AS table_schema, TABLE_NAME AS table_name, INDEX_NAME AS index_name, "
            + "SEQ_IN_INDEX AS ordinal_position, COLUMN_NAME AS column_name, EXPRESSION AS index_expression, COLLATION AS collation, "
            + "SUB_PART AS prefix_length, NULLABLE AS is_nullable FROM information_schema.STATISTICS WHERE TABLE_SCHEMA" + MetadataSchema
            + " AND TABLE_NAME = @table AND INDEX_NAME = @index ORDER BY SEQ_IN_INDEX";
        return database.ReadCatalogAsync(sql, MetadataParameters(schema, tableName, indexName), cancellationToken);
    }

    /// <summary>Lists foreign-key columns and referential actions in constraint order.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">Database name, or null for the current database.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Foreign-key columns and referenced columns.</returns>
    /// <exception cref="ArgumentException">An identifier is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ForeignKeysAsync(
        RelationalDatabase database,
        string tableName,
        string? schema,
        CancellationToken cancellationToken)
    {
        ValidateMetadataTable(database, tableName, schema);
        const string sql = "SELECT k.TABLE_SCHEMA AS table_schema, k.TABLE_NAME AS table_name, k.CONSTRAINT_NAME AS constraint_name, "
            + "k.ORDINAL_POSITION AS ordinal_position, k.COLUMN_NAME AS column_name, k.REFERENCED_TABLE_SCHEMA AS referenced_table_schema, "
            + "k.REFERENCED_TABLE_NAME AS referenced_table_name, k.REFERENCED_COLUMN_NAME AS referenced_column_name, "
            + "k.POSITION_IN_UNIQUE_CONSTRAINT AS position_in_unique_constraint, r.UPDATE_RULE AS update_rule, r.DELETE_RULE AS delete_rule "
            + "FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r "
            + "ON r.CONSTRAINT_SCHEMA = k.CONSTRAINT_SCHEMA AND r.CONSTRAINT_NAME = k.CONSTRAINT_NAME AND r.TABLE_NAME = k.TABLE_NAME "
            + "WHERE k.TABLE_SCHEMA" + MetadataSchema + " AND k.TABLE_NAME = @table ORDER BY k.CONSTRAINT_NAME, k.ORDINAL_POSITION";
        return database.ReadCatalogAsync(sql, MetadataParameters(schema, tableName), cancellationToken);
    }

    /// <summary>Validates the database and an optional MySQL schema.</summary>
    /// <param name="database">Database facade.</param>
    /// <param name="schema">Optional schema.</param>
    private static void ValidateMetadataSchema(RelationalDatabase database, string? schema)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (schema is not null)
        {
            RelationalCatalog.Validate(schema);
        }
    }

    /// <summary>Validates a database, table and optional schema.</summary>
    /// <param name="database">Database facade.</param>
    /// <param name="tableName">Table identifier.</param>
    /// <param name="schema">Optional schema.</param>
    private static void ValidateMetadataTable(RelationalDatabase database, string tableName, string? schema)
    {
        ValidateMetadataSchema(database, schema);
        RelationalCatalog.Validate(tableName);
    }

    /// <summary>Creates the bound catalog parameter set.</summary>
    /// <param name="schema">Optional schema.</param>
    /// <param name="tableName">Optional table identifier.</param>
    /// <param name="indexName">Optional index identifier.</param>
    /// <returns>Parameter values keyed by placeholder.</returns>
    private static Dictionary<string, object?> MetadataParameters(string? schema, string? tableName = null, string? indexName = null)
    {
        var parameters = new Dictionary<string, object?> { ["@schema"] = schema };
        if (tableName is not null)
        {
            parameters.Add("@table", tableName);
        }

        if (indexName is not null)
        {
            parameters.Add("@index", indexName);
        }

        return parameters;
    }
}
