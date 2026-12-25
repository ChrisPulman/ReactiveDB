// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Questions to a PostgreSQL server. They need version 12 or later and no special rights.</summary>
internal static class PostgreSqlQueries
{
    /// <summary>Leaves out the schemas of the server itself.</summary>
    private const string UserSchemas = "n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\\_%'";

    /// <summary>Identity of the collation that expressions have when none is named.</summary>
    private const string DefaultCollation = "100";

    /// <summary>Gets the queries.</summary>
    internal static ServerQueries All { get; } = new(
        new(
            """
            SELECT current_setting('server_version'), current_database()::text, current_user::text,
                (SELECT CASE WHEN ssl THEN 'Encrypted, ' || version ELSE 'Not encrypted' END FROM pg_stat_ssl WHERE pid = pg_backend_pid()),
                pg_database_size(current_database()),
                (SELECT count(*) FROM pg_stat_activity WHERE datname IS NOT NULL AND usename IS NOT NULL) || ' of ' || current_setting('max_connections'),
                (SELECT 100.0 * blks_hit / NULLIF(blks_hit + blks_read, 0) FROM pg_stat_database WHERE datname = current_database())::float8,
                (SELECT xact_commit + xact_rollback FROM pg_stat_database WHERE datname = current_database()),
                (SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()),
                pg_postmaster_start_time(), pg_is_in_recovery()
            """,
            new("Server version"),
            new(AdminNames.Database),
            new("Connected as"),
            new(AdminNames.Encryption),
            new("Database size", AdminFormat.Size),
            new("Connections"),
            new("Read from memory", AdminFormat.Percent),
            new("Transactions"),
            new("Deadlocks"),
            new("Running since", AdminFormat.Time),
            new("Replica", AdminFormat.YesNo)),
        new(
            $"""
            SELECT n.nspname::text, c.relname::text, GREATEST(c.reltuples, 0)::bigint, pg_total_relation_size(c.oid), pg_table_size(c.oid), pg_indexes_size(c.oid),
                s.n_dead_tup, (100.0 * s.n_dead_tup / NULLIF(s.n_live_tup + s.n_dead_tup, 0))::float8, s.seq_scan, s.idx_scan,
                GREATEST(s.last_vacuum, s.last_autovacuum), GREATEST(s.last_analyze, s.last_autoanalyze),
                EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = c.oid AND k.contype = 'p')
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace LEFT JOIN pg_stat_user_tables s ON s.relid = c.oid
            WHERE c.relkind IN ('r', 'p', 'm') AND {UserSchemas} ORDER BY 4 DESC, 1, 2
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new("Estimated rows"),
            new(AdminNames.Size, AdminFormat.Size),
            new("Rows size", AdminFormat.Size),
            new("Index size", AdminFormat.Size),
            new("Deleted rows"),
            new("Deleted share", AdminFormat.Percent),
            new("Full reads"),
            new("Index reads"),
            new("Last vacuum", AdminFormat.Time),
            new("Last statistics", AdminFormat.Time),
            new("Primary key", AdminFormat.YesNo)),
        new(
            $"""
            SELECT n.nspname::text, t.relname::text, i.relname::text, pg_relation_size(i.oid), s.idx_scan, x.indisunique,
                COALESCE((SELECT CASE c.contype WHEN 'p' THEN 'Primary key' WHEN 'u' THEN 'Unique constraint' ELSE 'Exclusion constraint' END FROM pg_constraint c
                    WHERE c.conindid = i.oid AND c.contype IN ('p', 'u', 'x')), CASE WHEN i.relispartition THEN 'Index of the partitioned table' ELSE '{AdminNames.OwnIndex}' END),
                x.indisvalid, am.amname::text, pg_get_indexdef(i.oid)
            FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid JOIN pg_class t ON t.oid = x.indrelid JOIN pg_namespace n ON n.oid = t.relnamespace
                JOIN pg_am am ON am.oid = i.relam LEFT JOIN pg_stat_user_indexes s ON s.indexrelid = i.oid
            WHERE {UserSchemas} ORDER BY 4 DESC, 1, 2, 3
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new(AdminNames.Index),
            new(AdminNames.Size, AdminFormat.Size),
            new("Reads"),
            new("Unique", AdminFormat.YesNo),
            new(AdminNames.Origin),
            new("Usable", AdminFormat.YesNo),
            new(AdminNames.Kind),
            new(AdminNames.Definition)),
        new(
            $"""
            SELECT n.nspname::text, t.relname::text, i.relname::text,
                array_to_string(ARRAY(SELECT concat_ws(' ', pg_get_indexdef(x.indexrelid, k, true),
                    (SELECT 'COLLATE ' || l.collname FROM pg_collation l WHERE l.oid = x.indcollation[k - 1]
                        AND l.oid <> COALESCE((SELECT a.attcollation FROM pg_attribute a WHERE a.attrelid = x.indrelid AND a.attnum = x.indkey[k - 1]), {DefaultCollation})),
                    (SELECT o.opcname FROM pg_opclass o WHERE o.oid = x.indclass[k - 1] AND NOT o.opcdefault),
                    CASE x.indoption[k - 1] WHEN 1 THEN 'DESC NULLS LAST' WHEN 2 THEN 'NULLS FIRST' WHEN 3 THEN 'DESC' END)
                    FROM generate_series(1, x.indnkeyatts) AS k), chr(31)), x.indisunique,
                x.indisprimary OR x.indisreplident OR i.relispartition OR EXISTS (SELECT 1 FROM pg_constraint c WHERE c.conindid = i.oid), pg_relation_size(i.oid),
                concat_ws(' ', am.amname, pg_get_expr(x.indpred, x.indrelid), CASE WHEN x.indnatts > x.indnkeyatts THEN i.oid::text END)
            FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid JOIN pg_class t ON t.oid = x.indrelid JOIN pg_namespace n ON n.oid = t.relnamespace JOIN pg_am am ON am.oid = i.relam
            WHERE x.indisvalid AND {UserSchemas}
            """),
        new(
            $"""
            SELECT 'connections', count(*)::float8, current_setting('max_connections')::float8 FROM pg_stat_activity WHERE datname IS NOT NULL
            UNION ALL SELECT 'blocked', count(*), 0 FROM pg_stat_activity WHERE cardinality(pg_blocking_pids(pid)) > 0
            UNION ALL SELECT 'idle', count(*), 0 FROM pg_stat_activity WHERE state LIKE 'idle in transaction%' AND now() - state_change > interval '5 minutes'
            UNION ALL SELECT 'wraparound', age(datfrozenxid)::float8, 2146483647 FROM pg_database WHERE datname = current_database()
            UNION ALL SELECT 'cache', blks_hit::float8, (blks_hit + blks_read)::float8 FROM pg_stat_database WHERE datname = current_database()
            UNION ALL SELECT 'invalid', count(*), 0 FROM pg_index WHERE NOT indisvalid
            UNION ALL SELECT 'dead', count(*), 0 FROM pg_stat_user_tables WHERE n_dead_tup > 10000 AND n_dead_tup > 0.2 * n_live_tup
            UNION ALL SELECT 'unanalyzed', count(*), 0 FROM pg_stat_user_tables WHERE n_live_tup > 1000 AND last_analyze IS NULL AND last_autoanalyze IS NULL
            UNION ALL SELECT 'keys', count(*), 0 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE c.relkind IN ('r', 'p') AND {UserSchemas} AND NOT EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = c.oid AND k.contype = 'p')
            """),
        new(
            """
            SELECT name, setting, unit, CASE WHEN boot_val IS DISTINCT FROM reset_val THEN true ELSE false END, boot_val, short_desc,
                CASE context WHEN 'user' THEN 'Each session' WHEN 'superuser' THEN 'Each session of an administrator' WHEN 'postmaster' THEN 'Restart of the server'
                    WHEN 'internal' THEN 'Cannot be changed' WHEN 'backend' THEN 'New sessions' WHEN 'superuser-backend' THEN 'New sessions of an administrator' ELSE 'Configuration file' END,
                category
            FROM pg_settings ORDER BY name
            """,
            new(AdminNames.Name),
            new(AdminNames.Value, AdminFormat.Id),
            new("Unit"),
            new("Changed", AdminFormat.YesNo),
            new(AdminNames.Default, AdminFormat.Id),
            new(AdminNames.Description),
            new("Changed by"),
            new("Category")))
    {
        Databases = new(
            """
            SELECT d.datname::text, CASE WHEN has_database_privilege(d.oid, 'CONNECT') THEN pg_database_size(d.oid) END, pg_get_userbyid(d.datdba)::text,
                pg_encoding_to_char(d.encoding)::text, d.datcollate::text, (SELECT s.numbackends FROM pg_stat_database s WHERE s.datid = d.oid), d.datname = current_database()
            FROM pg_database d WHERE NOT d.datistemplate ORDER BY 2 DESC NULLS LAST, 1
            """,
            new(AdminNames.Name),
            new(AdminNames.Size, AdminFormat.Size),
            new(AdminNames.Owner),
            new("Encoding"),
            new("Sort order"),
            new("Connections"),
            new("Open here", AdminFormat.YesNo)),
        Unused = new(
            $"""
            SELECT n.nspname::text, t.relname::text, i.relname::text, pg_relation_size(i.oid), s.idx_scan, pg_get_indexdef(i.oid),
                (SELECT d.stats_reset FROM pg_stat_database d WHERE d.datname = current_database())
            FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid JOIN pg_class t ON t.oid = x.indrelid JOIN pg_namespace n ON n.oid = t.relnamespace
            JOIN pg_stat_user_indexes s ON s.indexrelid = i.oid
            WHERE s.idx_scan = 0 AND NOT x.indisunique AND x.indisvalid AND NOT i.relispartition AND {UserSchemas} AND NOT EXISTS (SELECT 1 FROM pg_constraint c WHERE c.conindid = i.oid)
            ORDER BY 4 DESC, 1, 2, 3
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new(AdminNames.Index),
            new(AdminNames.Size, AdminFormat.Size),
            new("Reads"),
            new(AdminNames.Definition),
            new("Counted since", AdminFormat.Time)),
        Sessions = new(
            """
            SELECT pid, usename::text, datname::text, state, CASE WHEN state = 'active' THEN EXTRACT(EPOCH FROM clock_timestamp() - query_start)::float8 END,
                array_to_string(pg_blocking_pids(pid), ', '), left(query, 4000),
                EXTRACT(EPOCH FROM clock_timestamp() - xact_start)::float8, NULLIF(concat_ws(': ', wait_event_type, wait_event), ''), application_name, client_addr::text, backend_start
            FROM pg_stat_activity WHERE datname IS NOT NULL AND usename IS NOT NULL AND pid <> pg_backend_pid()
            ORDER BY cardinality(pg_blocking_pids(pid)) DESC, state = 'idle', query_start
            """,
            new(AdminNames.Session, AdminFormat.Id),
            new(AdminNames.User),
            new(AdminNames.Database),
            new(AdminNames.State),
            new(AdminNames.Duration, AdminFormat.Seconds),
            new(AdminNames.BlockedBy, AdminFormat.Id),
            new(AdminNames.Statement),
            new("Transaction", AdminFormat.Seconds),
            new("Waits for"),
            new("Application"),
            new(AdminNames.Host),
            new("Connected", AdminFormat.Time)),
        Locks = new(
            """
            SELECT l.pid, a.usename::text, l.granted, array_to_string(pg_blocking_pids(l.pid), ', '), l.relation::regclass::text, l.mode, l.locktype, left(a.query, 4000)
            FROM pg_locks l LEFT JOIN pg_stat_activity a ON a.pid = l.pid
            WHERE l.pid <> pg_backend_pid() AND (l.database IS NULL OR l.database = (SELECT oid FROM pg_database WHERE datname = current_database())) ORDER BY l.granted, l.pid, 5
            """,
            new(AdminNames.Session, AdminFormat.Id),
            new(AdminNames.User),
            new("Granted", AdminFormat.YesNo),
            new(AdminNames.BlockedBy, AdminFormat.Id),
            new(AdminNames.Table),
            new("Mode"),
            new(AdminNames.Kind),
            new(AdminNames.Statement)),
        Statements = new(
            """
            SELECT left(query, 4000), calls, total_exec_time / 1000, mean_exec_time / 1000, max_exec_time / 1000, rows, (100.0 * shared_blks_hit / NULLIF(shared_blks_hit + shared_blks_read,
                0))::float8
            FROM pg_stat_statements WHERE dbid = (SELECT oid FROM pg_database WHERE datname = current_database()) ORDER BY total_exec_time DESC LIMIT 200
            """,
            new(AdminNames.Statement),
            new("Runs"),
            new("Total time", AdminFormat.Seconds),
            new("Average time", AdminFormat.Seconds),
            new("Longest time", AdminFormat.Seconds),
            new(AdminNames.Rows),
            new("Read from memory", AdminFormat.Percent))
        {
            Condition = "SELECT 1 FROM pg_extension WHERE extname = 'pg_stat_statements'",
            Requirement = "This server does not collect statements. An administrator can add pg_stat_statements to shared_preload_libraries and run CREATE EXTENSION pg_stat_statements.",
        },
        Extensions = new(
            "SELECT name::text, installed_version IS NOT NULL, installed_version::text, default_version::text, comment FROM pg_available_extensions ORDER BY installed_version IS NULL, name",
            new(AdminNames.Name),
            new("Installed", AdminFormat.YesNo),
            new("Installed version"),
            new("Available version"),
            new(AdminNames.Description)),
        Accounts = new(
            """
            SELECT r.rolname::text, r.rolcanlogin, r.rolsuper, r.rolcreatedb, r.rolcreaterole, r.rolreplication,
                array_to_string(ARRAY(SELECT g.rolname FROM pg_auth_members m JOIN pg_roles g ON g.oid = m.roleid WHERE m.member = r.oid ORDER BY 1), ', '),
                r.rolvaliduntil, NULLIF(r.rolconnlimit, -1)
            FROM pg_roles r ORDER BY r.rolname LIKE 'pg\_%', r.rolname
            """,
            new(AdminNames.User),
            new("Can sign in", AdminFormat.YesNo),
            new("Administrator", AdminFormat.YesNo),
            new("Creates databases", AdminFormat.YesNo),
            new("Creates users", AdminFormat.YesNo),
            new("Replicates", AdminFormat.YesNo),
            new("Member of"),
            new("Valid until", AdminFormat.Time),
            new("Most connections")),
        Rights = new(
            $"""
            SELECT COALESCE(g.rolname, 'PUBLIC')::text, 'Database', NULL::text, d.datname::text, string_agg(a.privilege_type, ', '
                ORDER BY a.privilege_type), bool_or(a.is_grantable), pg_get_userbyid(d.datdba)::text
            FROM pg_database d CROSS JOIN LATERAL aclexplode(COALESCE(d.datacl, acldefault('d', d.datdba))) a LEFT JOIN pg_roles g ON g.oid = a.grantee
            WHERE NOT d.datistemplate GROUP BY 1, d.datname, d.datdba
            UNION ALL SELECT COALESCE(g.rolname, 'PUBLIC')::text, 'Schema', NULL::text, n.nspname::text, string_agg(a.privilege_type, ', '
                ORDER BY a.privilege_type), bool_or(a.is_grantable), pg_get_userbyid(n.nspowner)::text
            FROM pg_namespace n CROSS JOIN LATERAL aclexplode(COALESCE(n.nspacl, acldefault('n', n.nspowner))) a LEFT JOIN pg_roles g ON g.oid = a.grantee
            WHERE {UserSchemas} GROUP BY 1, n.nspname, n.nspowner
            UNION ALL SELECT COALESCE(g.rolname, 'PUBLIC')::text, CASE c.relkind WHEN 'S' THEN 'Sequence' ELSE 'Table' END, n.nspname::text, c.relname::text,
                string_agg(a.privilege_type, ', ' ORDER BY a.privilege_type), bool_or(a.is_grantable), pg_get_userbyid(c.relowner)::text
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace CROSS JOIN LATERAL aclexplode(COALESCE(c.relacl,
            acldefault(CASE c.relkind WHEN 'S' THEN 's'::"char" ELSE 'r'::"char" END, c.relowner))) a
                LEFT JOIN pg_roles g ON g.oid = a.grantee
            WHERE c.relkind IN ('r', 'v', 'm', 'p', 'f', 'S') AND {UserSchemas} GROUP BY 1, c.relkind, n.nspname, c.relname, c.relowner
            UNION ALL SELECT COALESCE(g.rolname, 'PUBLIC')::text, CASE d.defaclobjtype WHEN 'S' THEN '{AdminNames.NewSequences}' ELSE '{AdminNames.NewTables}' END, NULL::text, n.nspname::text,
                string_agg(a.privilege_type, ', ' ORDER BY a.privilege_type), bool_or(a.is_grantable), pg_get_userbyid(d.defaclrole)::text
            FROM pg_default_acl d JOIN pg_namespace n ON n.oid = d.defaclnamespace CROSS JOIN LATERAL aclexplode(d.defaclacl) a LEFT JOIN pg_roles g ON g.oid = a.grantee
            WHERE d.defaclobjtype IN ('r', 'S') AND {UserSchemas} GROUP BY 1, d.defaclobjtype, n.nspname, d.defaclrole
            ORDER BY 1, 2, 3, 4
            """,
            new(AdminNames.User),
            new(AdminNames.Kind),
            new(AdminNames.Schema),
            new(AdminNames.Name),
            new(AdminNames.Rights),
            new(AdminNames.MayPassOn, AdminFormat.YesNo),
            new(AdminNames.Owner)),
        CancelSql = static session => $"SELECT pg_cancel_backend({session})",
        EndSql = static session => $"SELECT pg_terminate_backend({session})",
    };
}
