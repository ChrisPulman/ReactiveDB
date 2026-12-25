// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Catalog queries for PostgreSQL. Definitions are written by the server, so that quoting and types are exact.</summary>
internal static class PostgreSqlCatalog
{
    /// <summary>Hides system schemas and everything that belongs to an extension.</summary>
    private const string Visible = """
        n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
          AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_depend e WHERE e.classid = 'pg_catalog.pg_namespace'::regclass AND e.objid = n.oid AND e.deptype = 'e')
        """;

    /// <summary>Tables and views with their schemas.</summary>
    private const string Tables = $"""
        pg_catalog.pg_class t JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace AND {Visible}
          AND t.relkind IN ('r', 'p', 'v', 'm', 'f')
          AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_depend e WHERE e.classid = 'pg_catalog.pg_class'::regclass AND e.objid = t.oid AND e.deptype = 'e')
        """;

    /// <summary>Name of a table and its schema.</summary>
    private const string Names = "n.nspname AS schema_name, t.relname AS table_name";

    /// <summary>Kind of a table or view.</summary>
    private const string Type = """
        CASE t.relkind WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE' WHEN 'p' THEN 'PARTITIONED TABLE'
          ELSE CASE WHEN t.relispartition THEN 'PARTITION' ELSE 'TABLE' END END AS type
        """;

    /// <summary>Row estimate of the last ANALYZE, or null before the first one.</summary>
    private const string Estimate = "CASE WHEN t.relkind IN ('r', 'm', 'f') AND t.reltuples >= 0 THEN t.reltuples::bigint END AS estimated_rows";

    /// <summary>Tables from which a table inherits, or of which it is a partition.</summary>
    private const string Parents = """
        FROM pg_catalog.pg_inherits i JOIN pg_catalog.pg_class p ON p.oid = i.inhparent JOIN pg_catalog.pg_namespace pn ON pn.oid = p.relnamespace WHERE i.inhrelid = t.oid
        """;

    /// <summary>Short type of a column whose default comes from a sequence of its own, so that its definition works without the sequence.</summary>
    private const string Serial = """
        SELECT CASE a.atttypid WHEN 'int2'::regtype THEN 'smallserial' WHEN 'int4'::regtype THEN 'serial' WHEN 'int8'::regtype THEN 'bigserial' END AS type
        FROM pg_catalog.pg_depend d WHERE x.expression LIKE 'nextval(%' AND a.attnotnull AND d.classid = 'pg_catalog.pg_class'::regclass
          AND d.refclassid = 'pg_catalog.pg_class'::regclass AND d.refobjid = a.attrelid AND d.refobjsubid = a.attnum AND d.deptype = 'a'
          AND x.expression = pg_catalog.format('nextval(%L::regclass)', d.objid::regclass::text)
        """;

    /// <summary>Constraints with their tables.</summary>
    private const string Constraints = $"pg_catalog.pg_constraint con JOIN {Tables} ON t.oid = con.conrelid";

    /// <summary>Constraint as part of CREATE TABLE.</summary>
    private const string Clause = "pg_catalog.format('CONSTRAINT %I %s', con.conname, pg_catalog.pg_get_constraintdef(con.oid)) AS clause";

    /// <summary>Sequences that no identity column or extension owns.</summary>
    private const string Sequences = $"""
        pg_catalog.pg_sequence s JOIN pg_catalog.pg_class c ON c.oid = s.seqrelid JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace AND {Visible}
          AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_depend e WHERE e.classid = 'pg_catalog.pg_class'::regclass AND e.objid = c.oid AND e.deptype IN ('e', 'i'))
        """;

    /// <summary>Functions and procedures that no extension owns.</summary>
    private const string Routines = $"""
        pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace AND {Visible}
          AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_depend e WHERE e.classid = 'pg_catalog.pg_proc'::regclass AND e.objid = p.oid AND e.deptype = 'e')
        """;

    /// <summary>Parameters of the functions with one name.</summary>
    private const string ParameterSql = $"""
        SELECT p.oid::text AS identity, COALESCE(p.proargnames[k.position], '') AS name, pg_catalog.format_type(k.type, NULL) AS data_type,
          CASE COALESCE(p.proargmodes[k.position], 'i') WHEN 'o' THEN 'OUT' WHEN 'b' THEN 'INOUT' WHEN 'v' THEN 'VARIADIC' WHEN 't' THEN 'TABLE' ELSE 'IN' END AS mode,
          CASE WHEN COALESCE(p.proargmodes[k.position], 'i') IN ('i', 'b', 'v') THEN pg_catalog.pg_get_function_arg_default(p.oid, k.position::int) END AS default_value
        FROM {Routines} CROSS JOIN LATERAL pg_catalog.unnest(COALESCE(p.proallargtypes, p.proargtypes::oid[])) WITH ORDINALITY AS k(type, position)
        WHERE n.nspname = @schema AND p.proname = @name ORDER BY p.oid, k.position
        """;

    /// <summary>Creates the catalog of a PostgreSQL database.</summary>
    /// <param name="query">Runs a query.</param>
    /// <returns>The catalog.</returns>
    internal static SchemaCatalog Create(CatalogQuery query) => new(new ServerCatalog(query, static (scope, _) => Queries(scope), null, null));

    /// <summary>Creates the queries for a scope.</summary>
    /// <param name="scope">Schema or entry.</param>
    /// <returns>The queries.</returns>
    private static CatalogQueries Queries(CatalogScope scope)
    {
        var schema = scope.Schema is null ? "true" : "n.nspname = @schema";
        var where = scope switch
        {
            { Tables.Count: not 0 } => $"{schema} AND {scope.Choice("n.nspname", "t.relname")}",
            { Name: null } => schema,
            _ => $"{schema} AND t.relname = @name",
        };
        return new()
        {
            Schemas = $"SELECT n.nspname AS name FROM pg_catalog.pg_namespace n WHERE {Visible} ORDER BY n.nspname",
            Relations = $"SELECT {Names}, {Type}, {Estimate} FROM {Tables} WHERE {where}",
            Counts = $"""
                SELECT (SELECT count(*) FROM {Sequences} WHERE {schema}) AS sequences, (SELECT count(*) FROM {Routines} WHERE {schema}) AS routines
                """,
            Tables = TableSql(where),
            Columns = ColumnSql(where),
            Keys = $"""
                SELECT {Names}, con.conname AS constraint_name, con.contype = 'p' AS is_primary, a.attname AS column_name, {Clause}
                FROM {Constraints} CROSS JOIN LATERAL pg_catalog.unnest(con.conkey) WITH ORDINALITY AS k(attnum, position)
                  JOIN pg_catalog.pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                WHERE con.contype IN ('p', 'u') AND {where} ORDER BY con.conrelid, con.contype, con.conname, k.position
                """,
            ForeignKeys = ReferenceSql(where),
            References = $"""
                SELECT {Names}, rn.nspname AS ref_schema, r.relname AS ref_table
                FROM {Constraints} JOIN pg_catalog.pg_class r ON r.oid = con.confrelid JOIN pg_catalog.pg_namespace rn ON rn.oid = r.relnamespace
                WHERE con.contype = 'f' AND con.conparentid = 0 ORDER BY 1, 2
                """,
            Checks = $"""
                SELECT {Names}, con.conname AS constraint_name, pg_catalog.pg_get_expr(con.conbin, con.conrelid, true) AS expression, {Clause}
                FROM {Constraints} WHERE con.contype = 'c' AND {where} ORDER BY con.conrelid, con.conname
                """,
            Indexes = IndexSql(where),
            Triggers = TriggerSql(where),
            Sequences = SequenceSql(scope.Name is null ? schema : $"{schema} AND c.relname = @name"),
            Routines = RoutineSql(scope.Name is null ? schema : $"{schema} AND p.proname = @name", scope.Name is not null),
            Parameters = ParameterSql,
            FindRelations = $"""
                SELECT {Names}, {Type} FROM {Tables}
                WHERE strpos(lower(n.nspname), @owner) > 0 AND strpos(lower(t.relname), @text) > 0
                ORDER BY strpos(lower(t.relname), @text), length(t.relname), t.relname, n.nspname LIMIT @limit
                """,
            FindColumns = $"""
                SELECT {Names}, a.attname AS column_name, pg_catalog.format_type(a.atttypid, a.atttypmod) AS data_type
                FROM {Tables} JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum > 0 AND NOT a.attisdropped
                WHERE strpos(lower(t.relname), @owner) > 0 AND strpos(lower(a.attname), @text) > 0
                ORDER BY strpos(lower(a.attname), @text), length(a.attname), a.attname, t.relname, n.nspname, a.attnum LIMIT @limit
                """,
            Dependents = DependentSql(scope.Column is not null),
        };
    }

    /// <summary>Writes the query for sizes, comments and the text around the columns.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TableSql(string where) => $"""
        SELECT {Names}, {Type}, {Estimate},
          CASE WHEN t.relkind IN ('r', 'm') THEN pg_catalog.pg_total_relation_size(t.oid) END AS bytes,
          pg_catalog.obj_description(t.oid, 'pg_class') AS comment,
          CASE WHEN t.relkind = 'v' THEN pg_catalog.format(E'CREATE VIEW %I.%I AS\n%s', n.nspname, t.relname, pg_catalog.pg_get_viewdef(t.oid, true))
            WHEN t.relkind = 'm' THEN pg_catalog.format(E'CREATE MATERIALIZED VIEW %I.%I AS\n%s', n.nspname, t.relname, pg_catalog.pg_get_viewdef(t.oid, true))
            WHEN t.relispartition THEN (SELECT pg_catalog.format('CREATE TABLE %I.%I PARTITION OF %I.%I %s', n.nspname, t.relname, pn.nspname, p.relname,
              pg_catalog.pg_get_expr(t.relpartbound, t.oid)) {Parents}) || COALESCE(' PARTITION BY ' || pg_catalog.pg_get_partkeydef(t.oid), '') END AS definition,
          pg_catalog.format(CASE WHEN t.relpersistence = 'u' THEN 'CREATE UNLOGGED TABLE %I.%I' WHEN t.relkind = 'f' THEN 'CREATE FOREIGN TABLE %I.%I' ELSE 'CREATE TABLE %I.%I' END,
            n.nspname, t.relname) AS opening,
          pg_catalog.concat(
            CASE WHEN NOT t.relispartition THEN (SELECT ' INHERITS (' || pg_catalog.string_agg(pg_catalog.format('%I.%I', pn.nspname, p.relname), ', ' ORDER BY i.inhseqno) || ')' {Parents}) END,
            CASE WHEN t.relkind = 'p' THEN ' PARTITION BY ' || pg_catalog.pg_get_partkeydef(t.oid) END,
            (SELECT ' SERVER ' || pg_catalog.quote_ident(s.srvname) || COALESCE(' OPTIONS ('
              || (SELECT pg_catalog.string_agg(pg_catalog.format('%I %L', o.option_name, o.option_value), ', ') FROM pg_catalog.pg_options_to_table(f.ftoptions) o) || ')', '')
              FROM pg_catalog.pg_foreign_table f JOIN pg_catalog.pg_foreign_server s ON s.oid = f.ftserver WHERE f.ftrelid = t.oid)) AS closing,
          CASE WHEN pg_catalog.obj_description(t.oid, 'pg_class') IS NOT NULL THEN pg_catalog.format('COMMENT ON %s %I.%I IS %L',
            CASE t.relkind WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE' ELSE 'TABLE' END,
            n.nspname, t.relname, pg_catalog.obj_description(t.oid, 'pg_class')) END AS trailer
        FROM {Tables} WHERE {where}
        """;

    /// <summary>Writes the query for columns.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string ColumnSql(string where) => $"""
        SELECT {Names}, a.attname AS column_name, pg_catalog.format_type(a.atttypid, a.atttypmod) AS data_type, a.attnotnull AS is_required,
          CASE y.typtype
            WHEN 'd' THEN pg_catalog.format_type(y.typbasetype, y.typtypmod)
            WHEN 'e' THEN 'enum(' || (SELECT pg_catalog.string_agg('''' || pg_catalog.replace(l.enumlabel, '''', '''''') || '''', ',' ORDER BY l.enumsortorder)
              FROM pg_catalog.pg_enum l WHERE l.enumtypid = y.oid) || ')' END AS storage_type,
          CASE WHEN a.attgenerated = '' THEN x.expression END AS column_default, a.attidentity <> '' AS is_identity,
          CASE WHEN a.attgenerated <> '' THEN x.expression END AS computed,
          pg_catalog.concat(pg_catalog.quote_ident(a.attname), ' ', COALESCE(z.type, pg_catalog.format_type(a.atttypid, a.atttypmod)),
            CASE WHEN a.attcollation <> 0 AND a.attcollation <> y.typcollation THEN (SELECT pg_catalog.format(' COLLATE %I.%I', ln.nspname, l.collname)
              FROM pg_catalog.pg_collation l JOIN pg_catalog.pg_namespace ln ON ln.oid = l.collnamespace WHERE l.oid = a.attcollation) END,
            CASE WHEN a.attgenerated <> '' THEN ' GENERATED ALWAYS AS (' || x.expression || CASE a.attgenerated WHEN 's' THEN ') STORED' ELSE ') VIRTUAL' END
              WHEN a.attidentity <> '' THEN CASE a.attidentity WHEN 'a' THEN ' GENERATED ALWAYS AS IDENTITY' ELSE ' GENERATED BY DEFAULT AS IDENTITY' END
                || COALESCE((SELECT pg_catalog.format(' (START WITH %s INCREMENT BY %s)', q.seqstart, q.seqincrement)
                  FROM pg_catalog.pg_depend d JOIN pg_catalog.pg_sequence q ON q.seqrelid = d.objid
                  WHERE d.classid = 'pg_catalog.pg_class'::regclass AND d.refclassid = 'pg_catalog.pg_class'::regclass AND d.refobjid = a.attrelid
                    AND d.refobjsubid = a.attnum AND d.deptype = 'i' AND (q.seqstart, q.seqincrement) <> (1, 1)), '')
              WHEN z.type IS NULL THEN ' DEFAULT ' || x.expression END,
            CASE WHEN a.attnotnull THEN ' NOT NULL' END) AS clause,
          CASE WHEN m.comment IS NOT NULL THEN pg_catalog.format('COMMENT ON COLUMN %I.%I.%I IS %L', n.nspname, t.relname, a.attname, m.comment) END AS trailer, m.comment
        FROM {Tables} JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum > 0 AND NOT a.attisdropped
          JOIN pg_catalog.pg_type y ON y.oid = a.atttypid
          LEFT JOIN LATERAL (SELECT pg_catalog.pg_get_expr(d.adbin, d.adrelid) AS expression FROM pg_catalog.pg_attrdef d WHERE d.adrelid = a.attrelid AND d.adnum = a.attnum) x ON true
          LEFT JOIN LATERAL ({Serial}) z ON true
          LEFT JOIN LATERAL (SELECT pg_catalog.col_description(a.attrelid, a.attnum) AS comment) m ON true
        WHERE {where} ORDER BY a.attrelid, a.attnum
        """;

    /// <summary>Writes the query for foreign keys.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string ReferenceSql(string where) => $"""
        SELECT {Names}, con.conname AS constraint_name, a.attname AS column_name, rn.nspname AS ref_schema, r.relname AS ref_table, ra.attname AS ref_column,
          CASE con.confdeltype WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' WHEN 'r' THEN 'RESTRICT' END AS on_delete,
          CASE con.confupdtype WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' WHEN 'r' THEN 'RESTRICT' END AS on_update, {Clause}
        FROM {Constraints} JOIN pg_catalog.pg_class r ON r.oid = con.confrelid JOIN pg_catalog.pg_namespace rn ON rn.oid = r.relnamespace
          CROSS JOIN LATERAL ROWS FROM (pg_catalog.unnest(con.conkey), pg_catalog.unnest(con.confkey)) WITH ORDINALITY AS k(attnum, target, position)
          JOIN pg_catalog.pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
          JOIN pg_catalog.pg_attribute ra ON ra.attrelid = con.confrelid AND ra.attnum = k.target
        WHERE con.contype = 'f' AND {where} ORDER BY con.conrelid, con.conname, k.position
        """;

    /// <summary>Writes the query for indexes. An exclusion constraint is listed as an index whose statement adds the constraint.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string IndexSql(string where) => $"""
        SELECT {Names}, i.relname AS index_name, x.indisunique AS is_unique, NULLIF(m.amname, 'btree') AS method,
          COALESCE(a.attname, pg_catalog.pg_get_indexdef(x.indexrelid, k.position, true)) AS part, pg_catalog.pg_get_expr(x.indpred, x.indrelid, true) AS filter,
          CASE WHEN o.oid IS NOT NULL THEN pg_catalog.format('ALTER TABLE %I.%I ADD CONSTRAINT %I %s', n.nspname, t.relname, o.conname, pg_catalog.pg_get_constraintdef(o.oid))
            WHEN NOT i.relispartition THEN pg_catalog.pg_get_indexdef(x.indexrelid) END AS definition
        FROM {Tables} JOIN pg_catalog.pg_index x ON x.indrelid = t.oid JOIN pg_catalog.pg_class i ON i.oid = x.indexrelid JOIN pg_catalog.pg_am m ON m.oid = i.relam
          CROSS JOIN LATERAL pg_catalog.generate_series(1, x.indnkeyatts::int) AS k(position)
          LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = x.indrelid AND a.attnum = x.indkey[k.position - 1] AND a.attnum <> 0
          LEFT JOIN pg_catalog.pg_constraint o ON o.conindid = x.indexrelid AND o.conrelid = x.indrelid AND o.contype IN ('p', 'u', 'x')
        WHERE (o.oid IS NULL OR o.contype = 'x') AND {where} ORDER BY x.indrelid, i.relname, k.position
        """;

    /// <summary>Writes the query for triggers.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string TriggerSql(string where) => $"""
        SELECT {Names}, g.tgname AS trigger_name, CASE WHEN g.tgtype & 64 <> 0 THEN 'INSTEAD OF ' WHEN g.tgtype & 2 <> 0 THEN 'BEFORE ' ELSE 'AFTER ' END
            || pg_catalog.concat_ws(' OR ', CASE WHEN g.tgtype & 4 <> 0 THEN 'INSERT' END, CASE WHEN g.tgtype & 16 <> 0 THEN 'UPDATE' END,
              CASE WHEN g.tgtype & 8 <> 0 THEN 'DELETE' END, CASE WHEN g.tgtype & 32 <> 0 THEN 'TRUNCATE' END)
            || CASE WHEN g.tgenabled = 'D' THEN ', DISABLED' ELSE '' END AS detail, pg_catalog.pg_get_triggerdef(g.oid, true) AS definition
        FROM {Tables} JOIN pg_catalog.pg_trigger g ON g.tgrelid = t.oid AND NOT g.tgisinternal WHERE {where} ORDER BY g.tgrelid, g.tgname
        """;

    /// <summary>Writes the query for sequences.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <returns>The query.</returns>
    private static string SequenceSql(string where) => $"""
        SELECT c.relname AS name, s.seqstart AS start_value, s.seqincrement AS increment_by, s.seqmin AS min_value, s.seqmax AS max_value, s.seqcycle AS cycle,
          CASE WHEN pg_catalog.has_sequence_privilege(c.oid, 'SELECT, USAGE') THEN pg_catalog.pg_sequence_last_value(c.oid) END AS last_value,
          (SELECT o.relname || '.' || a.attname FROM pg_catalog.pg_depend d JOIN pg_catalog.pg_class o ON o.oid = d.refobjid
            JOIN pg_catalog.pg_attribute a ON a.attrelid = d.refobjid AND a.attnum = d.refobjsubid
            WHERE d.classid = 'pg_catalog.pg_class'::regclass AND d.objid = c.oid AND d.refclassid = 'pg_catalog.pg_class'::regclass AND d.deptype = 'a') AS owner,
          pg_catalog.format('CREATE SEQUENCE %I.%I AS %s START WITH %s INCREMENT BY %s MINVALUE %s MAXVALUE %s CACHE %s', n.nspname, c.relname,
            pg_catalog.format_type(s.seqtypid, NULL), s.seqstart, s.seqincrement, s.seqmin, s.seqmax, s.seqcache) || CASE WHEN s.seqcycle THEN ' CYCLE' ELSE '' END AS definition
        FROM {Sequences} WHERE {where}
        """;

    /// <summary>Writes the query for functions and procedures.</summary>
    /// <param name="where">Condition of the scope.</param>
    /// <param name="withText">Whether to return their source text.</param>
    /// <returns>The query.</returns>
    private static string RoutineSql(string where, bool withText) => $"""
        SELECT p.oid::text AS identity, p.proname AS name, CASE p.prokind WHEN 'p' THEN 'PROCEDURE' WHEN 'a' THEN 'AGGREGATE' ELSE 'FUNCTION' END AS type,
          pg_catalog.pg_get_function_identity_arguments(p.oid) AS arguments, pg_catalog.pg_get_function_result(p.oid) AS returns, l.lanname AS language
          {(withText ? ", CASE WHEN p.prokind <> 'a' THEN pg_catalog.pg_get_functiondef(p.oid) END AS definition" : null)}
        FROM {Routines} JOIN pg_catalog.pg_language l ON l.oid = p.prolang WHERE {where} ORDER BY p.proname, arguments
        """;

    /// <summary>Writes the query for entries that refer to another entry.</summary>
    /// <param name="hasColumn">Whether only one column matters.</param>
    /// <returns>The query.</returns>
    private static string DependentSql(bool hasColumn)
    {
        const string link = "pg_catalog.pg_depend d ON d.refclassid = 'pg_catalog.pg_class'::regclass AND d.refobjid = r.oid";
        const string owner = "JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace";
        var column = hasColumn ? "JOIN pg_catalog.pg_attribute b ON b.attrelid = c.oid AND b.attname = @column" : null;
        var target = $"""
            WITH r AS (SELECT c.oid, {(hasColumn ? "b.attnum" : "NULL::int2 AS attnum")} FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace {column}
              WHERE n.nspname = @schema AND c.relname = @name)
            """;
        return $"""
            {target}
            SELECT 'FOREIGN KEY' AS reason, {Type}, n.nspname AS schema_name, t.relname AS name, NULL AS owner, con.conname AS detail
            FROM r JOIN pg_catalog.pg_constraint con ON con.confrelid = r.oid AND con.contype = 'f' AND con.conrelid <> r.oid AND con.conparentid = 0
              AND (r.attnum IS NULL OR r.attnum = ANY (con.confkey)) JOIN pg_catalog.pg_class t ON t.oid = con.conrelid {owner}
            UNION SELECT 'VIEW', {Type}, n.nspname, t.relname, NULL, NULL
            FROM r JOIN {link} AND (r.attnum IS NULL OR d.refobjsubid = r.attnum) JOIN pg_catalog.pg_rewrite w ON d.classid = 'pg_catalog.pg_rewrite'::regclass AND w.oid = d.objid
              JOIN pg_catalog.pg_class t ON t.oid = w.ev_class AND t.oid <> r.oid {owner}
            UNION SELECT 'DEFAULT', 'COLUMN', n.nspname, a.attname, t.relname, pg_catalog.pg_get_expr(f.adbin, f.adrelid)
            FROM r JOIN {link} JOIN pg_catalog.pg_attrdef f ON d.classid = 'pg_catalog.pg_attrdef'::regclass AND f.oid = d.objid AND f.adrelid <> r.oid
              JOIN pg_catalog.pg_class t ON t.oid = f.adrelid {owner} JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = f.adnum
            UNION SELECT 'INHERITS', {Type}, n.nspname, t.relname, NULL, NULL
            FROM r JOIN pg_catalog.pg_inherits i ON i.inhparent = r.oid AND r.attnum IS NULL JOIN pg_catalog.pg_class t ON t.oid = i.inhrelid {owner}
            ORDER BY 1, 3, 4
            """;
    }
}
