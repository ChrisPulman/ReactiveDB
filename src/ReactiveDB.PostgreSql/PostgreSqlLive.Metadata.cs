// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads PostgreSQL catalog metadata through a caller-supplied provider.</summary>
public static partial class PostgreSqlLive
{
    /// <summary>Schema binding name.</summary>
    private const string CatalogSchema = "@schema";

    /// <summary>Table binding name.</summary>
    private const string CatalogTable = "@table";

    /// <summary>Lists visible schemas in name order.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows containing schema_name.</returns>
    /// <exception cref="ArgumentNullException">The database is null.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SchemasAsync(
        RelationalDatabase database,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        const string sql = "SELECT schema_name AS schema_name FROM information_schema.schemata ORDER BY schema_name";
        return database.ReadCatalogAsync(sql, null, cancellationToken);
    }

    /// <summary>Lists visible views in a schema in name order.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows with schema, view name and definition.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ViewsAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        RelationalCatalog.Validate(schema);
        const string sql = "SELECT table_schema AS table_schema, table_name AS table_name, view_definition AS view_definition "
            + "FROM information_schema.views WHERE table_schema = @schema ORDER BY table_name";
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { [CatalogSchema] = schema }, cancellationToken);
    }

    /// <summary>Lists visible trigger events for a table in deterministic order.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Trigger name, event, timing and action metadata.</returns>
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
        const string sql = """
            SELECT trigger_schema AS trigger_schema, trigger_name AS trigger_name,
                   event_object_schema AS event_object_schema, event_object_table AS event_object_table,
                   event_manipulation AS event_manipulation, action_timing AS action_timing, action_statement AS action_statement
            FROM information_schema.triggers WHERE event_object_schema = @schema AND event_object_table = @table
            ORDER BY trigger_name, event_manipulation
            """;
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName }, cancellationToken);
    }

    /// <summary>Lists each index on a table, including partial indexes.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Index names, flags, definitions and optional predicates.</returns>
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
        const string sql = """
            SELECT n.nspname AS table_schema, t.relname AS table_name, x.relname AS index_name,
                   i.indisunique AS is_unique, i.indisprimary AS is_primary, i.indisvalid AS is_valid,
                   pg_catalog.pg_get_indexdef(i.indexrelid) AS index_definition,
                   pg_catalog.pg_get_expr(i.indpred, i.indrelid) AS filter_definition
            FROM pg_catalog.pg_index AS i
            JOIN pg_catalog.pg_class AS t ON t.oid = i.indrelid
            JOIN pg_catalog.pg_namespace AS n ON n.oid = t.relnamespace
            JOIN pg_catalog.pg_class AS x ON x.oid = i.indexrelid
            WHERE n.nspname = @schema AND t.relname = @table
            ORDER BY x.relname
            """;
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName }, cancellationToken);
    }

    /// <summary>Lists ordered index attributes, including expressions and included columns.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="indexName">Unqualified index name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>One row per index attribute in ordinal order.</returns>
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
        const string sql = """
            SELECT x.relname AS index_name, k.ordinal_position AS ordinal_position, a.attname AS column_name,
                   CASE WHEN k.attnum = 0 THEN pg_catalog.pg_get_indexdef(i.indexrelid, k.ordinal_position::int, true) ELSE NULL END AS expression,
                   (k.ordinal_position > i.indnkeyatts) AS is_included
            FROM pg_catalog.pg_index AS i
            JOIN pg_catalog.pg_class AS t ON t.oid = i.indrelid
            JOIN pg_catalog.pg_namespace AS n ON n.oid = t.relnamespace
            JOIN pg_catalog.pg_class AS x ON x.oid = i.indexrelid
            CROSS JOIN LATERAL unnest(i.indkey::smallint[]) WITH ORDINALITY AS k(attnum, ordinal_position)
            LEFT JOIN pg_catalog.pg_attribute AS a ON a.attrelid = i.indrelid AND a.attnum = k.attnum
            WHERE n.nspname = @schema AND t.relname = @table AND x.relname = @index
            ORDER BY k.ordinal_position
            """;
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName, ["@index"] = indexName }, cancellationToken);
    }

    /// <summary>Lists foreign-key column pairs in constraint and ordinal order.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="tableName">Unqualified table name.</param>
    /// <param name="schema">PostgreSQL schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Source and target columns with update and delete actions.</returns>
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
        const string sql = """
            SELECT c.conname AS constraint_name, k.ordinal_position AS ordinal_position, a.attname AS column_name,
                   rn.nspname AS referenced_schema, rt.relname AS referenced_table, ra.attname AS referenced_column,
                   CASE c.confupdtype WHEN 'a' THEN 'NO ACTION' WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' END AS on_update,
                   CASE c.confdeltype WHEN 'a' THEN 'NO ACTION' WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' END AS on_delete
            FROM pg_catalog.pg_constraint AS c
            JOIN pg_catalog.pg_class AS t ON t.oid = c.conrelid
            JOIN pg_catalog.pg_namespace AS n ON n.oid = t.relnamespace
            JOIN pg_catalog.pg_class AS rt ON rt.oid = c.confrelid
            JOIN pg_catalog.pg_namespace AS rn ON rn.oid = rt.relnamespace
            CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ordinal_position)
            JOIN pg_catalog.pg_attribute AS a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
            JOIN pg_catalog.pg_attribute AS ra ON ra.attrelid = c.confrelid AND ra.attnum = c.confkey[k.ordinal_position::int]
            WHERE c.contype = 'f' AND n.nspname = @schema AND t.relname = @table
            ORDER BY c.conname, k.ordinal_position
            """;
        return database.ReadCatalogAsync(sql, new Dictionary<string, object?> { [CatalogSchema] = schema, [CatalogTable] = tableName }, cancellationToken);
    }
}
