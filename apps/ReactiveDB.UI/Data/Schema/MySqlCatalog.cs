// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Catalog queries for MySQL and MariaDB, whose databases are shown as schemas.</summary>
internal static class MySqlCatalog
{
    /// <summary>Text that MariaDB includes in its version.</summary>
    private const string MariaDb = "MariaDB";

    /// <summary>System databases.</summary>
    private const string Hidden = "('information_schema', 'performance_schema', 'mysql', 'sys')";

    /// <summary>Name of the table being altered as SQL.</summary>
    private const string TableName = "CONCAT('`', REPLACE(t.TABLE_SCHEMA, '`', '``'), '`.`', REPLACE(t.TABLE_NAME, '`', '``'), '`')";

    /// <summary>Name of a column as SQL.</summary>
    private const string ColumnName = "CONCAT('`', REPLACE(t.COLUMN_NAME, '`', '``'), '`')";

    /// <summary>Name of a table and its schema.</summary>
    private const string Names = "t.TABLE_SCHEMA AS schema_name, t.TABLE_NAME AS table_name";

    /// <summary>Kind of a table or view.</summary>
    private const string Type = "CASE t.TABLE_TYPE WHEN 'VIEW' THEN 'VIEW' ELSE 'TABLE' END AS type";

    /// <summary>Characters at the start of a version.</summary>
    private static readonly System.Buffers.SearchValues<char> VersionCharacters = System.Buffers.SearchValues.Create("0123456789.");

    /// <summary>First MySQL version that lists row conditions.</summary>
    private static readonly Version CheckVersion = new(8, 0, 16);

    /// <summary>Creates the catalog of a MySQL or MariaDB server.</summary>
    /// <param name="query">Runs a query.</param>
    /// <returns>The catalog.</returns>
    internal static SchemaCatalog Create(CatalogQuery query) => new(new ServerCatalog(query, Queries, "SELECT VERSION() AS name", Quote));

    /// <summary>Quotes a name.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Quote(string name) => SqlName.Quote(name, '`', '`');

    /// <summary>Reports whether a MySQL server has row conditions and indexes over expressions.</summary>
    /// <param name="version">Server version.</param>
    /// <returns>Whether it is new enough.</returns>
    private static bool IsCurrent(string version)
    {
        var end = version.AsSpan().IndexOfAnyExcept(VersionCharacters);
        return Version.TryParse(end < 0 ? version : version.AsSpan(0, end), out var number) && number >= CheckVersion;
    }

    /// <summary>Creates the queries for a scope.</summary>
    /// <param name="scope">Schema or entry.</param>
    /// <param name="version">Server version.</param>
    /// <returns>The queries.</returns>
    private static CatalogQueries Queries(CatalogScope scope, string version)
    {
        var schema = Where(scope with { Name = null });
        var where = Where(scope);
        var isMariaDb = version.Contains(MariaDb, StringComparison.OrdinalIgnoreCase);
        var hasExpressions = !isMariaDb && IsCurrent(version);
        return new()
        {
            Schemas = $"SELECT SCHEMA_NAME AS name FROM information_schema.SCHEMATA WHERE SCHEMA_NAME NOT IN {Hidden} ORDER BY SCHEMA_NAME",
            Relations = $"SELECT {Names}, {Type}, t.TABLE_ROWS AS estimated_rows FROM information_schema.TABLES t WHERE {schema} AND t.TABLE_TYPE <> 'SEQUENCE'",
            Counts = """
                SELECT (SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = @schema AND TABLE_TYPE = 'SEQUENCE') AS sequences,
                  (SELECT COUNT(*) FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = @schema) AS routines
                """,
            Tables = TableSql(where),
            Views = $"SELECT {Names}, CONCAT('CREATE VIEW ', {TableName}, ' AS ', NULLIF(t.VIEW_DEFINITION, '')) AS definition FROM information_schema.VIEWS t WHERE {where}",
            Columns = ColumnSql(where, isMariaDb),
            ForeignKeys = $"""
                SELECT {Names}, t.CONSTRAINT_NAME AS constraint_name, t.COLUMN_NAME AS column_name, t.REFERENCED_TABLE_SCHEMA AS ref_schema,
                  t.REFERENCED_TABLE_NAME AS ref_table, t.REFERENCED_COLUMN_NAME AS ref_column
                FROM information_schema.KEY_COLUMN_USAGE t WHERE {where} AND t.REFERENCED_TABLE_NAME IS NOT NULL
                ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME, t.CONSTRAINT_NAME, t.ORDINAL_POSITION
                """,
            References = $"""
                SELECT t.CONSTRAINT_SCHEMA AS schema_name, t.TABLE_NAME AS table_name, t.UNIQUE_CONSTRAINT_SCHEMA AS ref_schema, t.REFERENCED_TABLE_NAME AS ref_table
                FROM information_schema.REFERENTIAL_CONSTRAINTS t WHERE t.CONSTRAINT_SCHEMA NOT IN {Hidden} ORDER BY t.CONSTRAINT_SCHEMA, t.TABLE_NAME
                """,
            Actions = ActionSql(Where(scope, "t.CONSTRAINT_SCHEMA")),
            Checks = isMariaDb || hasExpressions ? CheckSql(scope, isMariaDb) : null,
            Indexes = IndexSql(where, hasExpressions),
            Triggers = TriggerSql(Where(scope, "t.EVENT_OBJECT_SCHEMA", "t.EVENT_OBJECT_TABLE")),
            Sequences = $"SELECT t.TABLE_NAME AS name FROM information_schema.TABLES t WHERE {schema} AND t.TABLE_TYPE = 'SEQUENCE'",
            Sequence = scope is { Schema: { } owner, Name: { } name } ? SequenceSql(owner, name) : null,
            Routines = $"""
                SELECT CONCAT(t.ROUTINE_TYPE, t.ROUTINE_NAME) AS identity, t.ROUTINE_NAME AS name, t.ROUTINE_TYPE AS type, t.DTD_IDENTIFIER AS returns, t.ROUTINE_BODY AS language
                FROM information_schema.ROUTINES t WHERE t.ROUTINE_SCHEMA = @schema{(scope.Name is null ? null : " AND t.ROUTINE_NAME = @name")}
                """,
            Parameters = """
                SELECT CONCAT(ROUTINE_TYPE, SPECIFIC_NAME) AS identity, PARAMETER_NAME AS name, DTD_IDENTIFIER AS data_type, COALESCE(PARAMETER_MODE, 'IN') AS mode
                FROM information_schema.PARAMETERS WHERE SPECIFIC_SCHEMA = @schema AND SPECIFIC_NAME = @name AND ORDINAL_POSITION > 0 ORDER BY ORDINAL_POSITION
                """,
            FindRelations = $"""
                SELECT {Names}, {Type} FROM information_schema.TABLES t
                WHERE {schema} AND t.TABLE_TYPE <> 'SEQUENCE' AND LOCATE(@owner, LOWER(t.TABLE_SCHEMA)) > 0 AND LOCATE(@text, LOWER(t.TABLE_NAME)) > 0
                ORDER BY LOCATE(@text, LOWER(t.TABLE_NAME)), CHAR_LENGTH(t.TABLE_NAME), t.TABLE_NAME, t.TABLE_SCHEMA LIMIT @limit
                """,
            FindColumns = $"""
                SELECT {Names}, t.COLUMN_NAME AS column_name, t.COLUMN_TYPE AS data_type FROM information_schema.COLUMNS t
                WHERE {schema} AND LOCATE(@owner, LOWER(t.TABLE_NAME)) > 0 AND LOCATE(@text, LOWER(t.COLUMN_NAME)) > 0
                ORDER BY LOCATE(@text, LOWER(t.COLUMN_NAME)), CHAR_LENGTH(t.COLUMN_NAME), t.COLUMN_NAME, t.TABLE_NAME, t.TABLE_SCHEMA LIMIT @limit
                """,
            Dependents = DependentSql(scope.Column is not null),
            Original = Original,
        };
    }

    /// <summary>Writes the condition of a scope. Constant comparisons let the server open only the tables that are needed.</summary>
    /// <param name="scope">Schema or table.</param>
    /// <param name="schema">Column holding the schema.</param>
    /// <param name="table">Column holding the table.</param>
    /// <returns>The condition.</returns>
    private static string Where(CatalogScope scope, string schema = "t.TABLE_SCHEMA", string table = "t.TABLE_NAME")
    {
        var name = scope.Name is null ? null : $" AND {table} = @name";
        var tables = scope.Tables.Count == 0 ? null : $" AND {scope.Choice(schema, table)}";
        return $"{schema} {(scope.Schema is null ? $"NOT IN {Hidden}" : "= @schema")}{name}{tables}";
    }

    /// <summary>Writes the query for foreign key actions.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string ActionSql(string where) => $"""
        SELECT t.CONSTRAINT_SCHEMA AS schema_name, t.TABLE_NAME AS table_name, t.CONSTRAINT_NAME AS constraint_name, t.DELETE_RULE AS on_delete, t.UPDATE_RULE AS on_update
        FROM information_schema.REFERENTIAL_CONSTRAINTS t WHERE {where}
        """;

    /// <summary>Writes the query for triggers.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TriggerSql(string where) => $"""
        SELECT t.EVENT_OBJECT_SCHEMA AS schema_name, t.EVENT_OBJECT_TABLE AS table_name, t.TRIGGER_NAME AS trigger_name, CONCAT(t.ACTION_TIMING, ' ', t.EVENT_MANIPULATION) AS detail,
          CONCAT('CREATE TRIGGER `', REPLACE(t.TRIGGER_SCHEMA, '`', '``'), '`.`', REPLACE(t.TRIGGER_NAME, '`', '``'), '` ', t.ACTION_TIMING, ' ', t.EVENT_MANIPULATION, ' ON `',
            REPLACE(t.EVENT_OBJECT_SCHEMA, '`', '``'), '`.`', REPLACE(t.EVENT_OBJECT_TABLE, '`', '``'), '` FOR EACH ROW ', t.ACTION_STATEMENT) AS definition
        FROM information_schema.TRIGGERS t WHERE {where}
        ORDER BY t.EVENT_OBJECT_SCHEMA, t.EVENT_OBJECT_TABLE, t.ACTION_TIMING DESC, t.EVENT_MANIPULATION, t.ACTION_ORDER
        """;

    /// <summary>Writes the statement that returns the stored definition of an entry.</summary>
    /// <param name="item">Table, sequence or routine.</param>
    /// <returns>The statement, or null when the queries have the definition.</returns>
    private static string? Original(CatalogItem item)
    {
        var name = $"{Quote(item.Schema ?? string.Empty)}.{Quote(item.Name)}";
        return item switch
        {
            { Kind: CatalogKind.Table } => $"SHOW CREATE TABLE {name}",
            { Kind: CatalogKind.Sequence } => $"SHOW CREATE SEQUENCE {name}",
            { Kind: CatalogKind.Routine, Subtype: "PROCEDURE" } => $"SHOW CREATE PROCEDURE {name}",
            { Kind: CatalogKind.Routine } => $"SHOW CREATE FUNCTION {name}",
            _ => null,
        };
    }

    /// <summary>Writes the query for the state of a sequence, which only MariaDB has.</summary>
    /// <param name="schema">Schema name.</param>
    /// <param name="name">Sequence name.</param>
    /// <returns>The query.</returns>
    private static string SequenceSql(string schema, string name) => $"""
        SELECT start_value, increment AS increment_by, minimum_value AS min_value, maximum_value AS max_value, cycle_option AS cycle,
          CASE WHEN next_not_cached_value <> start_value THEN next_not_cached_value - increment END AS last_value
        FROM {Quote(schema)}.{Quote(name)}
        """;

    /// <summary>Writes the query for sizes, comments and the text around the columns.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TableSql(string where) => $"""
        SELECT {Names}, {Type}, t.TABLE_ROWS AS estimated_rows, t.DATA_LENGTH + t.INDEX_LENGTH AS bytes,
          CASE WHEN t.TABLE_TYPE <> 'VIEW' THEN NULLIF(t.TABLE_COMMENT, '') END AS comment,
          CASE WHEN t.TABLE_TYPE <> 'VIEW' THEN CONCAT('CREATE TABLE ', {TableName}) END AS opening,
          CONCAT(COALESCE(CONCAT(' ENGINE=', t.ENGINE), ''), COALESCE(CONCAT(' COLLATE=', t.TABLE_COLLATION), ''),
            CASE WHEN t.TABLE_COMMENT = '' THEN '' ELSE CONCAT(' COMMENT=', QUOTE(t.TABLE_COMMENT)) END) AS closing,
          CASE WHEN t.TABLE_TYPE = 'VIEW' AND t.TABLE_COMMENT NOT IN ('', 'VIEW') THEN t.TABLE_COMMENT END AS problem
        FROM information_schema.TABLES t WHERE {where} AND t.TABLE_TYPE <> 'SEQUENCE'
        """;

    /// <summary>Writes the query for columns. The two servers store default values differently.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <param name="isMariaDb">Whether defaults are already SQL.</param>
    /// <returns>The query.</returns>
    private static string ColumnSql(string where, bool isMariaDb)
    {
        var fallback = isMariaDb
            ? "NULLIF(t.COLUMN_DEFAULT, 'NULL')"
            : """
              CASE WHEN t.COLUMN_DEFAULT IS NULL THEN NULL
                WHEN t.EXTRA LIKE '%DEFAULT_GENERATED%'
                  THEN CASE WHEN t.COLUMN_DEFAULT LIKE 'CURRENT_TIMESTAMP%' THEN t.COLUMN_DEFAULT ELSE CONCAT('(', REPLACE(t.COLUMN_DEFAULT, '\\''', ''''), ')') END
                WHEN t.NUMERIC_PRECISION IS NOT NULL OR t.DATA_TYPE = 'bit' THEN t.COLUMN_DEFAULT ELSE QUOTE(t.COLUMN_DEFAULT) END
              """;
        const string computed = @"NULLIF(REPLACE(t.GENERATION_EXPRESSION, '\\''', ''''), '')";
        return $"""
            SELECT {Names}, t.COLUMN_NAME AS column_name, t.COLUMN_TYPE AS data_type, t.IS_NULLABLE = 'NO' AS is_required, {fallback} AS column_default,
              t.EXTRA LIKE '%auto_increment%' AS is_identity, {computed} AS computed,
              CONCAT({ColumnName}, ' ', t.COLUMN_TYPE, COALESCE(CONCAT(' COLLATE ', t.COLLATION_NAME), ''),
                COALESCE(CONCAT(' GENERATED ALWAYS AS (', {computed}, CASE WHEN t.EXTRA LIKE '%STORED%' THEN ') STORED' ELSE ') VIRTUAL' END), ''),
                CASE WHEN t.IS_NULLABLE = 'NO' THEN ' NOT NULL' ELSE '' END, COALESCE(CONCAT(' DEFAULT ', {fallback}), ''),
                CASE WHEN t.EXTRA LIKE '%auto_increment%' THEN ' AUTO_INCREMENT' ELSE '' END,
                CASE WHEN t.EXTRA LIKE '%on update%' THEN CONCAT(' ', SUBSTRING(t.EXTRA, LOCATE('on update', LOWER(t.EXTRA)))) ELSE '' END,
                CASE WHEN t.COLUMN_COMMENT = '' THEN '' ELSE CONCAT(' COMMENT ', QUOTE(t.COLUMN_COMMENT)) END) AS clause, NULLIF(t.COLUMN_COMMENT, '') AS comment
            FROM information_schema.COLUMNS t WHERE {where} ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME, t.ORDINAL_POSITION
            """;
    }

    /// <summary>Writes the query for row conditions. MariaDB names the condition of a column after the column, which cannot be used to remove it.</summary>
    /// <param name="scope">Schema or table.</param>
    /// <param name="isMariaDb">Whether conditions name their table.</param>
    /// <returns>The query.</returns>
    private static string CheckSql(CatalogScope scope, bool isMariaDb) => isMariaDb
        ? $"""
          SELECT t.*, t.CONSTRAINT_SCHEMA AS schema_name, t.CHECK_CLAUSE AS expression
          FROM information_schema.CHECK_CONSTRAINTS t WHERE {Where(scope, "t.CONSTRAINT_SCHEMA")} ORDER BY t.TABLE_NAME, t.CONSTRAINT_NAME
          """
        : $"""
          SELECT {Names}, t.CONSTRAINT_NAME AS constraint_name, REPLACE(c.CHECK_CLAUSE, '\\''', '''') AS expression
          FROM information_schema.TABLE_CONSTRAINTS t JOIN information_schema.CHECK_CONSTRAINTS c ON c.CONSTRAINT_SCHEMA = t.CONSTRAINT_SCHEMA AND c.CONSTRAINT_NAME = t.CONSTRAINT_NAME
          WHERE t.CONSTRAINT_TYPE = 'CHECK' AND {Where(scope)} ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME, t.CONSTRAINT_NAME
          """;

    /// <summary>Writes the query for indexes. Unique indexes over complete columns are the unique constraints of these servers.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <param name="hasExpressions">Whether indexes can contain expressions.</param>
    /// <returns>The query.</returns>
    private static string IndexSql(string where, bool hasExpressions)
    {
        var expression = hasExpressions ? @"REPLACE(t.EXPRESSION, '\\''', '''')" : "NULL";
        return $"""
            SELECT {Names}, t.INDEX_NAME AS index_name, t.NON_UNIQUE = 0 AS is_unique, t.INDEX_NAME = 'PRIMARY' AS is_primary,
              t.NON_UNIQUE = 0 AND (t.INDEX_NAME = 'PRIMARY' OR (t.SUB_PART IS NULL AND t.COLUMN_NAME IS NOT NULL)) AS is_key, NULLIF(t.INDEX_TYPE, 'BTREE') AS method,
              COALESCE(t.COLUMN_NAME, {expression}) AS part,
              CONCAT(COALESCE({ColumnName}, CONCAT('(', {expression}, ')')), COALESCE(CONCAT('(', t.SUB_PART, ')'), ''), CASE WHEN t.COLLATION = 'D' THEN ' DESC' ELSE '' END) AS term,
              CONCAT('CREATE ', CASE WHEN t.NON_UNIQUE = 0 THEN 'UNIQUE ' WHEN t.INDEX_TYPE IN ('FULLTEXT', 'SPATIAL') THEN CONCAT(t.INDEX_TYPE, ' ') ELSE '' END,
                'INDEX `', REPLACE(t.INDEX_NAME, '`', '``'), '` ON ', {TableName}) AS opening
            FROM information_schema.STATISTICS t WHERE {where} ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME, t.INDEX_NAME, t.SEQ_IN_INDEX
            """;
    }

    /// <summary>Writes the query for entries that refer to another entry. Views and defaults are searched for the quoted name.</summary>
    /// <param name="hasColumn">Whether only one column matters.</param>
    /// <returns>The query.</returns>
    private static string DependentSql(bool hasColumn)
    {
        const string target = "CONCAT('`', REPLACE(@schema, '`', '``'), '`.`', REPLACE(@name, '`', '``'), '`')";
        var referenced = hasColumn ? " AND t.REFERENCED_COLUMN_NAME = @column" : null;
        var mentioned = hasColumn ? " AND LOCATE(CONCAT('.`', REPLACE(@column, '`', '``'), '`'), t.VIEW_DEFINITION) > 0" : null;
        return $"""
            SELECT DISTINCT 'FOREIGN KEY' AS reason, 'TABLE' AS type, {Names.Replace("table_name", "name", StringComparison.Ordinal)}, NULL AS owner, t.CONSTRAINT_NAME AS detail
            FROM information_schema.KEY_COLUMN_USAGE t WHERE t.REFERENCED_TABLE_SCHEMA = @schema AND t.REFERENCED_TABLE_NAME = @name{referenced}
              AND NOT (t.TABLE_SCHEMA = @schema AND t.TABLE_NAME = @name)
            UNION ALL SELECT 'VIEW', 'VIEW', t.TABLE_SCHEMA, t.TABLE_NAME, NULL, NULL FROM information_schema.VIEWS t
            WHERE LOCATE({target}, t.VIEW_DEFINITION) > 0{mentioned} AND NOT (t.TABLE_SCHEMA = @schema AND t.TABLE_NAME = @name)
            UNION ALL SELECT 'DEFAULT', 'COLUMN', t.TABLE_SCHEMA, t.COLUMN_NAME, t.TABLE_NAME, t.COLUMN_DEFAULT FROM information_schema.COLUMNS t
            WHERE LOCATE({target}, t.COLUMN_DEFAULT) > 0
            """;
    }
}
