// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Catalog queries for SQL Server. Other databases of the server are read through three-part names.</summary>
internal static class SqlServerCatalog
{
    /// <summary>Name of a table and its schema.</summary>
    private const string Names = "s.name AS schema_name, t.name AS table_name";

    /// <summary>Kind of a table or view.</summary>
    private const string Type = "CASE t.type WHEN 'V' THEN 'VIEW' ELSE 'TABLE' END AS type";

    /// <summary>Name of a table as SQL.</summary>
    private const string TableName = "CONCAT(QUOTENAME(s.name), N'.', QUOTENAME(t.name))";

    /// <summary>Types of functions and procedures.</summary>
    private const string RoutineTypes = "('P', 'PC', 'FN', 'FS', 'IF', 'TF', 'FT', 'AF')";

    /// <summary>First identifier of the schemas that the server creates for its fixed roles, such as db_owner.</summary>
    private const string FixedRoles = "16384";

    /// <summary>Declared type of a column or parameter <c>c</c> whose type is <c>y</c>.</summary>
    private const string TypeName = $"CASE WHEN y.is_user_defined = 1 THEN CONCAT(QUOTENAME(ys.name), N'.', QUOTENAME(y.name)) ELSE {BaseType} END";

    /// <summary>Type that the server provides, also below a type that users named.</summary>
    private const string BaseType = $"""
        CASE WHEN {SystemType} IN (N'nvarchar', N'nchar') THEN CONCAT({SystemType}, N'(', CASE c.max_length WHEN -1 THEN N'max' ELSE CAST(c.max_length / 2 AS nvarchar(10)) END, N')')
          WHEN {SystemType} IN (N'varchar', N'char', N'varbinary', N'binary') THEN CONCAT({SystemType}, N'(', CASE c.max_length WHEN -1 THEN N'max' ELSE CAST(c.max_length AS nvarchar(10)) END, N')')
          WHEN {SystemType} IN (N'decimal', N'numeric') THEN CONCAT({SystemType}, N'(', c.precision, N',', c.scale, N')')
          WHEN {SystemType} IN (N'datetime2', N'datetimeoffset', N'time') THEN CONCAT({SystemType}, N'(', c.scale, N')')
          WHEN {SystemType} = N'float' AND c.precision <> 53 THEN CONCAT({SystemType}, N'(', c.precision, N')') ELSE {SystemType} END
        """;

    /// <summary>Name of the type that the server provides. Types with methods, such as geography, have only their own name.</summary>
    private const string SystemType =
        $"CASE WHEN y.system_type_id = 189 THEN N'{ColumnModel.RowVersion}' WHEN y.is_user_defined = 1 AND y.is_assembly_type = 0 THEN TYPE_NAME(y.system_type_id) ELSE y.name END";

    /// <summary>Type below a type that users named, or null.</summary>
    private const string StorageType = $"CASE WHEN y.is_user_defined = 1 AND y.is_assembly_type = 0 THEN {BaseType} END";

    /// <summary>Creates the catalog of a SQL Server database.</summary>
    /// <param name="query">Runs a query.</param>
    /// <returns>The catalog.</returns>
    internal static SchemaCatalog Create(CatalogQuery query) =>
        new(new ServerCatalog((sql, parameters, token) => query(WithoutWaiting(sql, parameters?.Count > 0), parameters, token), static (scope, _) => Queries(scope), null, Quote));

    /// <summary>Lets a query about the catalog read what an open transaction has changed. It would otherwise wait for the end of that transaction.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="hasParameters">Whether the query has parameters. The driver then runs it in the same way, so that the setting ends with it.</param>
    /// <returns>The query.</returns>
    internal static string WithoutWaiting(string sql, bool hasParameters)
    {
        var text = $"SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;\n{sql}";
        return hasParameters ? text : $"EXEC sp_executesql {SqlServerLiteral.National(text)}";
    }

    /// <summary>Quotes a name.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Quote(string name) => SqlName.Quote(name, '[', ']');

    /// <summary>Creates the queries for a scope.</summary>
    /// <param name="scope">Database, schema or entry.</param>
    /// <returns>The queries.</returns>
    private static CatalogQueries Queries(CatalogScope scope)
    {
        var sys = scope.Database is null ? "sys" : $"{Quote(scope.Database)}.sys";
        var tables = $"{sys}.objects AS t JOIN {sys}.schemas AS s ON s.schema_id = t.schema_id AND t.type IN ('U', 'V') AND t.is_ms_shipped = 0";
        var schema = scope.Schema is null ? "1 = 1" : "s.name = @schema";
        var where = scope switch
        {
            { Tables.Count: not 0 } => $"{schema} AND {scope.Choice("s.name", "t.name")}",
            { Name: null } => schema,
            _ => $"{schema} AND t.name = @name",
        };
        return new()
        {
            Databases = "SELECT d.name FROM sys.databases AS d WHERE d.database_id > 4 AND d.name <> DB_NAME() AND d.state = 0 AND HAS_DBACCESS(d.name) = 1 ORDER BY d.name",
            Schemas = $"""
                SELECT s.name FROM {sys}.schemas AS s
                WHERE (s.schema_id < {FixedRoles} AND s.name NOT IN (N'sys', N'guest', N'INFORMATION_SCHEMA')) OR EXISTS (
                  SELECT 1 FROM {sys}.objects AS o
                  WHERE o.schema_id = s.schema_id AND o.is_ms_shipped = 0 AND o.type IN ('U', 'V', 'SO', 'P', 'PC', 'FN', 'FS', 'IF', 'TF', 'FT', 'AF')) ORDER BY s.name
                """,
            Relations = $"SELECT {Names}, {Type}, {RowSql(sys)} AS estimated_rows FROM {tables} WHERE {where}",
            Counts = $"""
                SELECT COUNT(CASE WHEN o.type = 'SO' THEN 1 END) AS sequences, COUNT(CASE WHEN o.type IN {RoutineTypes} THEN 1 END) AS routines
                FROM {sys}.objects AS o JOIN {sys}.schemas AS s ON s.schema_id = o.schema_id WHERE o.is_ms_shipped = 0 AND s.name = @schema
                """,
            Tables = TableSql(sys, tables, where),
            Columns = ColumnSql(sys, tables, where, scope.Database is null ? "DB_NAME()" : SqlServerLiteral.National(scope.Database)),
            Keys = KeySql(sys, tables, where),
            ForeignKeys = ReferenceSql(sys, tables, where),
            References = $"""
                SELECT {Names}, rs.name AS ref_schema, r.name AS ref_table FROM {tables} JOIN {sys}.foreign_keys AS f ON f.parent_object_id = t.object_id
                  JOIN {sys}.objects AS r ON r.object_id = f.referenced_object_id JOIN {sys}.schemas AS rs ON rs.schema_id = r.schema_id ORDER BY s.name, t.name
                """,
            Checks = $"""
                SELECT {Names}, k.name AS constraint_name, k.definition AS expression FROM {tables} JOIN {sys}.check_constraints AS k ON k.parent_object_id = t.object_id
                WHERE {where} ORDER BY t.object_id, k.name
                """,
            Indexes = IndexSql(sys, tables, where),
            Triggers = TriggerSql(sys, tables, where),
            Sequences = SequenceSql(sys, scope.Name is null ? schema : $"{schema} AND q.name = @name"),
            Routines = RoutineSql(sys, scope.Name is not null, scope.Name is null ? schema : $"{schema} AND o.name = @name"),
            Parameters = ParameterSql(sys),
            Defaults = SqlServerParameters.WithDefaults,
            FindRelations = $"""
                SELECT TOP (@limit) {Names}, {Type} FROM {tables}
                WHERE (@owner = N'' OR CHARINDEX(@owner, LOWER(s.name)) > 0) AND (@text = N'' OR CHARINDEX(@text, LOWER(t.name)) > 0)
                ORDER BY CHARINDEX(@text, LOWER(t.name)), LEN(t.name), t.name, s.name
                """,
            FindColumns = $"""
                SELECT TOP (@limit) {Names}, c.name AS column_name, {TypeName} AS data_type
                FROM {tables} JOIN {sys}.columns AS c ON c.object_id = t.object_id JOIN {sys}.types AS y ON y.user_type_id = c.user_type_id
                  JOIN {sys}.schemas AS ys ON ys.schema_id = y.schema_id
                WHERE (@owner = N'' OR CHARINDEX(@owner, LOWER(t.name)) > 0) AND (@text = N'' OR CHARINDEX(@text, LOWER(c.name)) > 0)
                ORDER BY CHARINDEX(@text, LOWER(c.name)), LEN(c.name), c.name, t.name, s.name
                """,
            Dependents = DependentSql(sys, scope.Column is not null),
        };
    }

    /// <summary>Writes the row estimate of a table without counting its rows.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <returns>A scalar subquery.</returns>
    private static string RowSql(string sys) =>
        $"CASE t.type WHEN 'U' THEN (SELECT SUM(p.rows) FROM {sys}.partitions AS p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) END";

    /// <summary>Writes the query for sizes, comments and definitions.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TableSql(string sys, string tables, string where) => $"""
        SELECT {Names}, {Type}, {RowSql(sys)} AS estimated_rows,
          (SELECT SUM(a.total_pages) * 8192 FROM {sys}.partitions AS p JOIN {sys}.allocation_units AS a ON a.container_id = p.partition_id WHERE p.object_id = t.object_id) AS bytes,
          (SELECT CAST(e.value AS nvarchar(max)) FROM {sys}.extended_properties AS e
            WHERE e.class = 1 AND e.major_id = t.object_id AND e.minor_id = 0 AND e.name = N'MS_Description') AS comment,
          CASE t.type WHEN 'U' THEN CONCAT(N'CREATE TABLE ', {TableName}) END AS opening, m.definition, CASE t.type WHEN 'V' THEN N'GO' END AS separator,
          CASE t.type WHEN 'U' THEN {CommentSql(sys, "t.object_id", "0", string.Empty)} END AS trailer
        FROM {tables} LEFT JOIN {sys}.sql_modules AS m ON m.object_id = t.object_id WHERE {where}
        """;

    /// <summary>Writes the statement that stores the description of a table or column.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="table">Identity of the table.</param>
    /// <param name="column">Number of the column, or 0 for the table.</param>
    /// <param name="level">Further parts of the statement as SQL.</param>
    /// <returns>A scalar subquery that is null without a description.</returns>
    private static string CommentSql(string sys, string table, string column, string level) => $"""
        (SELECT CONCAT(N'EXEC sp_addextendedproperty N''MS_Description'', N''', REPLACE(CAST(e.value AS nvarchar(max)), N'''', N''''''),
            N''', N''SCHEMA'', N', QUOTENAME(s.name, ''''), N', N''TABLE'', N', QUOTENAME(t.name, ''''){level})
          FROM {sys}.extended_properties AS e WHERE e.class = 1 AND e.major_id = {table} AND e.minor_id = {column} AND e.name = N'MS_Description')
        """;

    /// <summary>Writes the query for columns.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <param name="database">Name of the database as SQL, whose collation the definitions leave out.</param>
    /// <returns>The query.</returns>
    private static string ColumnSql(string sys, string tables, string where, string database) => $"""
        SELECT {Names}, c.name AS column_name, {TypeName} AS data_type, {StorageType} AS storage_type,
          CASE WHEN c.is_nullable = 1 OR g.is_persisted = 0 THEN 0 ELSE 1 END AS is_required, d.definition AS column_default, c.is_identity, g.definition AS computed,
          (SELECT CAST(e.value AS nvarchar(max)) FROM {sys}.extended_properties AS e
            WHERE e.class = 1 AND e.major_id = c.object_id AND e.minor_id = c.column_id AND e.name = N'MS_Description') AS comment,
          CONCAT(QUOTENAME(c.name), N' ',
            CASE WHEN g.definition IS NOT NULL THEN CONCAT(N'AS ', g.definition, CASE g.is_persisted WHEN 1 THEN CONCAT(N' PERSISTED', CASE c.is_nullable WHEN 0 THEN N' NOT NULL' END) END)
            ELSE CONCAT({TypeName}, CASE WHEN c.collation_name <> CAST(DATABASEPROPERTYEX({database}, 'Collation') AS nvarchar(128)) THEN CONCAT(N' COLLATE ', c.collation_name) END,
              CASE WHEN i.object_id IS NOT NULL THEN CONCAT(N' IDENTITY(', CAST(i.seed_value AS nvarchar(40)), N',', CAST(i.increment_value AS nvarchar(40)), N')') END,
              CASE c.is_sparse WHEN 1 THEN N' SPARSE' END, CASE c.is_nullable WHEN 1 THEN N' NULL' ELSE N' NOT NULL' END, CASE c.is_rowguidcol WHEN 1 THEN N' ROWGUIDCOL' END,
              CASE WHEN d.definition IS NOT NULL THEN CONCAT(CASE d.is_system_named WHEN 0 THEN CONCAT(N' CONSTRAINT ', QUOTENAME(d.name)) END, N' DEFAULT ', d.definition) END) END) AS clause,
          CASE t.type WHEN 'U' THEN {CommentSql(sys, "c.object_id", "c.column_id", ", N', N''COLUMN'', N', QUOTENAME(c.name, '''')")} END AS trailer
        FROM {tables} JOIN {sys}.columns AS c ON c.object_id = t.object_id JOIN {sys}.types AS y ON y.user_type_id = c.user_type_id
          JOIN {sys}.schemas AS ys ON ys.schema_id = y.schema_id
          LEFT JOIN {sys}.default_constraints AS d ON d.object_id = c.default_object_id
          LEFT JOIN {sys}.identity_columns AS i ON i.object_id = c.object_id AND i.column_id = c.column_id
          LEFT JOIN {sys}.computed_columns AS g ON g.object_id = c.object_id AND g.column_id = c.column_id
        WHERE {where} ORDER BY t.object_id, c.column_id
        """;

    /// <summary>Writes the query for indexes that do not belong to constraints. Column store indexes have no order, so their columns are not marked as included.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string IndexSql(string sys, string tables, string where) => $"""
        SELECT {Names}, i.name AS index_name, i.is_unique, NULLIF(i.type_desc, N'NONCLUSTERED') AS method, c.name AS part,
          CONCAT(QUOTENAME(c.name), CASE x.is_descending_key WHEN 1 THEN N' DESC' END) AS term, CASE WHEN i.type IN (5, 6) THEN 0 ELSE x.is_included_column END AS is_included,
          i.filter_definition AS filter,
          CASE WHEN i.type IN (1, 2, 6)
          THEN CONCAT(N'CREATE ', CASE i.is_unique WHEN 1 THEN N'UNIQUE ' END, i.type_desc COLLATE DATABASE_DEFAULT, N' INDEX ', QUOTENAME(i.name), N' ON ', {TableName}) END AS opening,
          CASE i.type WHEN 5 THEN CONCAT(N'CREATE CLUSTERED COLUMNSTORE INDEX ', QUOTENAME(i.name), N' ON ', {TableName}) END AS definition
        FROM {tables} JOIN {sys}.indexes AS i ON i.object_id = t.object_id AND i.type > 0 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0 AND i.is_hypothetical = 0
          JOIN {sys}.index_columns AS x ON x.object_id = i.object_id AND x.index_id = i.index_id JOIN {sys}.columns AS c ON c.object_id = x.object_id AND c.column_id = x.column_id
        WHERE {where} ORDER BY t.object_id, i.name, x.is_included_column, x.key_ordinal, x.index_column_id
        """;

    /// <summary>Writes the query for key columns.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string KeySql(string sys, string tables, string where) => $"""
        SELECT {Names}, k.name AS constraint_name, CASE k.type WHEN 'PK' THEN 1 ELSE 0 END AS is_primary, c.name AS column_name,
          CASE WHEN k.type = 'PK' AND i.type = 2 THEN N'NONCLUSTERED' WHEN k.type = 'UQ' AND i.type = 1 THEN N'CLUSTERED' END AS method
        FROM {tables} JOIN {sys}.key_constraints AS k ON k.parent_object_id = t.object_id
          JOIN {sys}.indexes AS i ON i.object_id = k.parent_object_id AND i.index_id = k.unique_index_id
          JOIN {sys}.index_columns AS x ON x.object_id = k.parent_object_id AND x.index_id = k.unique_index_id AND x.key_ordinal > 0
          JOIN {sys}.columns AS c ON c.object_id = x.object_id AND c.column_id = x.column_id
        WHERE {where} ORDER BY t.object_id, k.type, k.name, x.key_ordinal
        """;

    /// <summary>Writes the query for foreign keys.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string ReferenceSql(string sys, string tables, string where) => $"""
        SELECT {Names}, f.name AS constraint_name, c.name AS column_name, rs.name AS ref_schema, r.name AS ref_table, rc.name AS ref_column,
          f.delete_referential_action_desc AS on_delete, f.update_referential_action_desc AS on_update
        FROM {tables} JOIN {sys}.foreign_keys AS f ON f.parent_object_id = t.object_id JOIN {sys}.foreign_key_columns AS x ON x.constraint_object_id = f.object_id
          JOIN {sys}.columns AS c ON c.object_id = x.parent_object_id AND c.column_id = x.parent_column_id
          JOIN {sys}.objects AS r ON r.object_id = f.referenced_object_id JOIN {sys}.schemas AS rs ON rs.schema_id = r.schema_id
          JOIN {sys}.columns AS rc ON rc.object_id = x.referenced_object_id AND rc.column_id = x.referenced_column_id
        WHERE {where} ORDER BY t.object_id, f.name, x.constraint_column_id
        """;

    /// <summary>Writes the query for triggers.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="tables">Tables and their schemas.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TriggerSql(string sys, string tables, string where) => $"""
        SELECT {Names}, g.name AS trigger_name, CONCAT(CASE g.is_instead_of_trigger WHEN 1 THEN N'INSTEAD OF ' ELSE N'AFTER ' END,
          STUFF(CONCAT(CASE WHEN EXISTS (SELECT 1 FROM {sys}.trigger_events AS e WHERE e.object_id = g.object_id AND e.type = 1) THEN N', INSERT' END,
            CASE WHEN EXISTS (SELECT 1 FROM {sys}.trigger_events AS e WHERE e.object_id = g.object_id AND e.type = 2) THEN N', UPDATE' END,
            CASE WHEN EXISTS (SELECT 1 FROM {sys}.trigger_events AS e WHERE e.object_id = g.object_id AND e.type = 3) THEN N', DELETE' END), 1, 2, N''),
          CASE g.is_disabled WHEN 1 THEN N', DISABLED' END) AS detail, m.definition
        FROM {tables} JOIN {sys}.triggers AS g ON g.parent_id = t.object_id LEFT JOIN {sys}.sql_modules AS m ON m.object_id = g.object_id
        WHERE {where} ORDER BY t.object_id, g.name
        """;

    /// <summary>Writes the query for functions and procedures.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="withText">Whether to return their source text.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string RoutineSql(string sys, bool withText, string where) => $"""
        SELECT CAST(o.object_id AS nvarchar(20)) AS [identity], o.name, CASE WHEN o.type IN ('P', 'PC') THEN 'PROCEDURE' WHEN o.type = 'AF' THEN 'AGGREGATE' ELSE 'FUNCTION' END AS type,
          CASE WHEN o.type IN ('IF', 'TF', 'FT') THEN N'table' ELSE (SELECT {TypeName} FROM {sys}.parameters AS c JOIN {sys}.types AS y ON y.user_type_id = c.user_type_id
            JOIN {sys}.schemas AS ys ON ys.schema_id = y.schema_id WHERE c.object_id = o.object_id AND c.parameter_id = 0) END AS returns,
          CASE WHEN o.type IN ('PC', 'FS', 'FT', 'AF') THEN N'CLR' ELSE N'SQL' END AS language{(withText ? ", m.definition" : null)}
        FROM {sys}.objects AS o JOIN {sys}.schemas AS s ON s.schema_id = o.schema_id LEFT JOIN {sys}.sql_modules AS m ON m.object_id = o.object_id
        WHERE o.type IN {RoutineTypes} AND o.is_ms_shipped = 0 AND {where}
        """;

    /// <summary>Writes the query for the parameters of the functions with one name.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <returns>The query.</returns>
    private static string ParameterSql(string sys) => $"""
        SELECT CAST(o.object_id AS nvarchar(20)) AS [identity], c.name, {TypeName} AS data_type, CASE c.is_output WHEN 1 THEN 'OUT' ELSE 'IN' END AS mode
        FROM {sys}.objects AS o JOIN {sys}.schemas AS s ON s.schema_id = o.schema_id JOIN {sys}.parameters AS c ON c.object_id = o.object_id AND c.parameter_id > 0
          JOIN {sys}.types AS y ON y.user_type_id = c.user_type_id JOIN {sys}.schemas AS ys ON ys.schema_id = y.schema_id
        WHERE s.name = @schema AND o.name = @name ORDER BY c.parameter_id
        """;

    /// <summary>Writes the query for sequences.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string SequenceSql(string sys, string where)
    {
        static string Text(string column) => $"CAST(q.{column} AS nvarchar(40))";
        return $"""
            SELECT q.name, {Text("start_value")} AS start_value, {Text("increment")} AS increment_by, {Text("minimum_value")} AS min_value, {Text("maximum_value")} AS max_value,
              q.is_cycling AS cycle, CASE WHEN q.current_value <> q.start_value THEN {Text("current_value")} END AS last_value,
              CONCAT(N'CREATE SEQUENCE ', QUOTENAME(s.name), N'.', QUOTENAME(q.name), N' AS ', y.name, N' START WITH ', {Text("start_value")}, N' INCREMENT BY ', {Text("increment")},
                N' MINVALUE ', {Text("minimum_value")}, N' MAXVALUE ', {Text("maximum_value")}, CASE q.is_cycling WHEN 1 THEN N' CYCLE' END) AS definition
            FROM {sys}.sequences AS q JOIN {sys}.schemas AS s ON s.schema_id = q.schema_id JOIN {sys}.types AS y ON y.user_type_id = q.user_type_id WHERE {where}
            """;
    }

    /// <summary>Writes the query for entries that refer to another entry.</summary>
    /// <param name="sys">Catalog schema.</param>
    /// <param name="hasColumn">Whether only one column matters.</param>
    /// <returns>The query.</returns>
    private static string DependentSql(string sys, bool hasColumn)
    {
        var referenced = $"FROM {sys}.objects AS r JOIN {sys}.schemas AS rs ON rs.schema_id = r.schema_id AND rs.name = @schema AND r.name = @name";
        var foreign = hasColumn
            ? $"""
               AND EXISTS (SELECT 1 FROM {sys}.foreign_key_columns AS x JOIN {sys}.columns AS c ON c.object_id = x.referenced_object_id AND c.column_id = x.referenced_column_id
                 WHERE x.constraint_object_id = f.object_id AND c.name = @column)
               """
            : null;

        // Only bound references record their columns. The text of the entry decides about a reference without one.
        var used = hasColumn
            ? $"AND (d.referenced_minor_id = 0 OR EXISTS (SELECT 1 FROM {sys}.columns AS c WHERE c.object_id = r.object_id AND c.column_id = d.referenced_minor_id AND c.name = @column))"
            : null;
        var definition = hasColumn ? $"(SELECT m.definition FROM {sys}.sql_modules AS m WHERE m.object_id = t.object_id)" : "NULL";
        var keys = $"""
            SELECT DISTINCT 'FOREIGN KEY' AS reason, 'TABLE' AS type, s.name AS schema_name, t.name AS name, CAST(NULL AS sysname) AS owner, CAST(f.name AS nvarchar(max)) AS detail,
              CAST(NULL AS nvarchar(max)) AS definition
            {referenced} JOIN {sys}.foreign_keys AS f ON f.referenced_object_id = r.object_id AND f.parent_object_id <> r.object_id {foreign}
              JOIN {sys}.objects AS t ON t.object_id = f.parent_object_id JOIN {sys}.schemas AS s ON s.schema_id = t.schema_id
            """;

        // Only owners may read what uses an entry. The server otherwise refuses the whole query.
        var uses = SqlServerLiteral.National($"{sys}.sql_expression_dependencies");
        return $"""
            IF HAS_PERMS_BY_NAME({uses}, 'OBJECT', 'SELECT') = 0
            {keys}
            ELSE
            {keys}
            UNION SELECT CASE WHEN t.type = 'V' THEN 'VIEW' ELSE 'ROUTINE' END, CASE WHEN t.type = 'V' THEN 'VIEW' ELSE 'ROUTINE' END, s.name, t.name, NULL, NULL, {definition}
            {referenced} JOIN {sys}.sql_expression_dependencies AS d ON d.referenced_id = r.object_id AND d.referencing_class = 1 {used}
              JOIN {sys}.objects AS t ON t.object_id = d.referencing_id AND t.object_id <> r.object_id AND t.type IN ('V', 'P', 'FN', 'IF', 'TF')
              JOIN {sys}.schemas AS s ON s.schema_id = t.schema_id
            UNION SELECT 'DEFAULT', 'COLUMN', s.name, c.name, t.name, k.definition, NULL
            {referenced} JOIN {sys}.sql_expression_dependencies AS d ON d.referenced_id = r.object_id AND d.referencing_class = 1
              JOIN {sys}.default_constraints AS k ON k.object_id = d.referencing_id AND k.parent_object_id <> r.object_id
              JOIN {sys}.objects AS t ON t.object_id = k.parent_object_id JOIN {sys}.schemas AS s ON s.schema_id = t.schema_id
              JOIN {sys}.columns AS c ON c.object_id = k.parent_object_id AND c.column_id = k.parent_column_id
            """;
    }
}
