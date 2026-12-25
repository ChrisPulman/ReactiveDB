// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Questions to SQL Server 2017 or later. They follow its documentation and were not run against a server.</summary>
internal static class SqlServerQueries
{
    /// <summary>Joins allocated pages to tables.</summary>
    private const string Pages = "JOIN sys.partitions p ON p.object_id = t.object_id JOIN sys.allocation_units a ON a.container_id = CASE a.type WHEN 2 THEN p.partition_id ELSE p.hobt_id END";

    /// <summary>Gets the queries.</summary>
    internal static ServerQueries All { get; } = new(
        new(
            """
            SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)), CAST(SERVERPROPERTY('Edition') AS nvarchar(128)), DB_NAME(), SUSER_SNAME(),
                (SELECT SUM(CAST(size AS bigint)) * 8192 FROM sys.database_files), (SELECT SUM(CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) * 8192 FROM sys.database_files),
                (SELECT recovery_model_desc FROM sys.databases WHERE database_id = DB_ID())
            """,
            new("Server version"),
            new("Edition"),
            new(AdminNames.Database),
            new("Connected as"),
            new("Size of the files", AdminFormat.Size),
            new("Used", AdminFormat.Size),
            new("Recovery model")),
        new(
            $"""
            SELECT s.name, t.name, SUM(CASE WHEN p.index_id IN (0, 1) AND a.type = 1 THEN p.rows ELSE 0 END), SUM(a.total_pages) * 8192,
                SUM(CASE WHEN p.index_id IN (0, 1) THEN a.total_pages ELSE 0 END) * 8192,
                SUM(CASE WHEN p.index_id > 1 THEN a.total_pages ELSE 0 END) * 8192, SUM(a.total_pages - a.used_pages) * 8192, OBJECTPROPERTY(t.object_id, 'TableHasPrimaryKey')
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id {Pages}
            WHERE t.is_ms_shipped = 0 GROUP BY s.name, t.name, t.object_id ORDER BY 4 DESC, 1, 2
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new(AdminNames.Rows),
            new(AdminNames.Size, AdminFormat.Size),
            new("Rows size", AdminFormat.Size),
            new("Index size", AdminFormat.Size),
            new("Unused", AdminFormat.Size),
            new("Primary key", AdminFormat.YesNo)),
        new(
            $"""
            SELECT s.name, t.name, i.name, STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal, ic.index_column_id),
                (SELECT SUM(ps.used_page_count) * 8192 FROM sys.dm_db_partition_stats ps WHERE ps.object_id = i.object_id
                AND ps.index_id = i.index_id), i.is_unique,
                CASE WHEN i.is_primary_key = 1 THEN 'Primary key' WHEN i.is_unique_constraint = 1 THEN 'Unique constraint' ELSE '{AdminNames.OwnIndex}' END, i.is_disabled, i.type_desc
            FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            GROUP BY s.name, t.name, i.name, i.object_id, i.index_id, i.is_unique, i.is_primary_key, i.is_unique_constraint, i.is_disabled, i.type_desc ORDER BY 5 DESC, 1, 2, 3
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new(AdminNames.Index),
            new(AdminNames.Columns),
            new(AdminNames.Size, AdminFormat.Size),
            new("Unique", AdminFormat.YesNo),
            new(AdminNames.Origin),
            new("Disabled", AdminFormat.YesNo),
            new(AdminNames.Kind)),
        new(
            """
            SELECT s.name, t.name, i.name, STRING_AGG(CONCAT(c.name, CASE ic.is_descending_key WHEN 1 THEN ' DESC' END), NCHAR(31)) WITHIN GROUP (ORDER BY ic.key_ordinal), i.is_unique,
                CASE WHEN i.is_primary_key = 1 OR i.is_unique_constraint = 1 THEN 1 ELSE 0 END, NULL,
                CONCAT(i.type_desc, i.filter_definition, CASE WHEN EXISTS (SELECT 1 FROM sys.index_columns n WHERE n.object_id = i.object_id AND n.index_id = i.index_id
                AND n.is_included_column = 1) THEN i.name END)
            FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0 JOIN sys.columns c ON c.object_id = ic.object_id
                AND c.column_id = ic.column_id
            WHERE i.is_disabled = 0 AND i.is_hypothetical = 0
            GROUP BY s.name, t.name, i.name, i.object_id, i.index_id, i.is_unique, i.is_primary_key, i.is_unique_constraint, i.type_desc, i.filter_definition
            """),
        new(
            """
            SELECT 'keys', COUNT(*), 0 FROM sys.tables t WHERE t.is_ms_shipped = 0 AND OBJECTPROPERTY(t.object_id, 'TableHasPrimaryKey') = 0
            UNION ALL SELECT 'blocked', COUNT(*), 0 FROM sys.dm_exec_requests WHERE blocking_session_id <> 0
            UNION ALL SELECT 'idle', COUNT(*), 0 FROM sys.dm_exec_sessions WHERE is_user_process = 1 AND open_transaction_count > 0 AND status = 'sleeping'
                AND last_request_end_time < DATEADD(minute, -5, SYSDATETIME())
            UNION ALL SELECT 'invalid', COUNT(*), 0 FROM sys.indexes WHERE is_disabled = 1
            UNION ALL SELECT 'free', SUM(CAST(size AS bigint) - CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) * 8192, SUM(CAST(size AS bigint)) * 8192 FROM sys.database_files WHERE type = 0
            """),
        new(
            "SELECT name, CAST(value_in_use AS nvarchar(128)), CAST(value AS nvarchar(128)), description, is_dynamic, is_advanced FROM sys.configurations ORDER BY name",
            new(AdminNames.Name),
            new(AdminNames.Value, AdminFormat.Id),
            new("Configured", AdminFormat.Id),
            new(AdminNames.Description),
            new("Without a restart", AdminFormat.YesNo),
            new("Advanced", AdminFormat.YesNo)))
    {
        Databases = new(
            """
            SELECT d.name, (SELECT SUM(CAST(f.size AS bigint)) * 8192 FROM sys.master_files f WHERE f.database_id = d.database_id),
                d.state_desc, d.recovery_model_desc, d.compatibility_level, d.create_date,
                CASE WHEN d.database_id = DB_ID() THEN 1 ELSE 0 END
            FROM sys.databases d ORDER BY 2 DESC, 1
            """,
            new(AdminNames.Name),
            new(AdminNames.Size, AdminFormat.Size),
            new(AdminNames.State),
            new("Recovery model"),
            new("Compatibility", AdminFormat.Id),
            new("Created", AdminFormat.Time),
            new("Open here", AdminFormat.YesNo)),
        Unused = new(
            """
            SELECT s.name, t.name, i.name, (SELECT SUM(ps.used_page_count) * 8192 FROM sys.dm_db_partition_stats ps WHERE ps.object_id = i.object_id AND ps.index_id = i.index_id), u.user_updates,
                (SELECT sqlserver_start_time FROM sys.dm_os_sys_info)
            FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id
                LEFT JOIN sys.dm_db_index_usage_stats u ON u.database_id = DB_ID() AND u.object_id = i.object_id AND u.index_id = i.index_id
            WHERE i.index_id > 1 AND i.is_unique = 0 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0 AND COALESCE(u.user_seeks + u.user_scans + u.user_lookups, 0) = 0 ORDER BY 4 DESC, 1, 2, 3
            """,
            new(AdminNames.Schema),
            new(AdminNames.Table),
            new(AdminNames.Index),
            new(AdminNames.Size, AdminFormat.Size),
            new("Updates"),
            new("Counted since", AdminFormat.Time)),
        Sessions = new(
            """
            SELECT s.session_id, s.login_name, DB_NAME(s.database_id), COALESCE(r.status, s.status), r.total_elapsed_time / 1000.0, NULLIF(r.blocking_session_id, 0), LEFT(q.text, 4000), r.wait_type,
                s.program_name, s.host_name, s.login_time
            FROM sys.dm_exec_sessions s LEFT JOIN sys.dm_exec_requests r ON r.session_id = s.session_id OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) q
            WHERE s.is_user_process = 1 AND s.session_id <> @@SPID ORDER BY CASE WHEN r.session_id IS NULL THEN 1 ELSE 0 END, 5 DESC
            """,
            new(AdminNames.Session, AdminFormat.Id),
            new(AdminNames.User),
            new(AdminNames.Database),
            new(AdminNames.State),
            new(AdminNames.Duration, AdminFormat.Seconds),
            new(AdminNames.BlockedBy, AdminFormat.Id),
            new(AdminNames.Statement),
            new("Waits for"),
            new("Application"),
            new(AdminNames.Host),
            new("Connected", AdminFormat.Time)),
        Locks = new(
            """
            SELECT l.request_session_id, CASE l.request_status WHEN 'GRANT' THEN 1 ELSE 0 END, NULLIF(r.blocking_session_id, 0),
                CASE l.resource_type WHEN 'OBJECT' THEN OBJECT_NAME(l.resource_associated_entity_id) END, l.request_mode, l.resource_type
            FROM sys.dm_tran_locks l LEFT JOIN sys.dm_exec_requests r ON r.session_id = l.request_session_id
            WHERE l.resource_database_id = DB_ID() AND l.request_session_id <> @@SPID ORDER BY 2, 1
            """,
            new(AdminNames.Session, AdminFormat.Id),
            new("Granted", AdminFormat.YesNo),
            new(AdminNames.BlockedBy, AdminFormat.Id),
            new(AdminNames.Table),
            new("Mode"),
            new(AdminNames.Kind)),
        Statements = new(
            """
            SELECT TOP (200) SUBSTRING(q.text, s.statement_start_offset / 2 + 1,
                (CASE s.statement_end_offset WHEN -1 THEN DATALENGTH(q.text) ELSE s.statement_end_offset END - s.statement_start_offset) / 2 + 1),
                s.execution_count, s.total_elapsed_time / 1e6, s.total_elapsed_time / 1e6 / s.execution_count, s.max_elapsed_time / 1e6, s.total_rows, s.total_logical_reads
            FROM sys.dm_exec_query_stats s CROSS APPLY sys.dm_exec_sql_text(s.sql_handle) q ORDER BY s.total_elapsed_time DESC
            """,
            new(AdminNames.Statement),
            new("Runs"),
            new("Total time", AdminFormat.Seconds),
            new("Average time", AdminFormat.Seconds),
            new("Longest time", AdminFormat.Seconds),
            new("Rows returned"),
            new("Pages read")),
        Accounts = new(
            """
            SELECT p.name, p.type_desc, p.default_schema_name, STRING_AGG(r.name, ', '), p.create_date
            FROM sys.database_principals p LEFT JOIN sys.database_role_members m ON m.member_principal_id = p.principal_id LEFT JOIN sys.database_principals r ON r.principal_id = m.role_principal_id
            WHERE p.type <> 'R' GROUP BY p.name, p.type_desc, p.default_schema_name, p.create_date ORDER BY p.name
            """,
            new(AdminNames.User),
            new(AdminNames.Kind),
            new("Default schema"),
            new("Member of"),
            new("Created", AdminFormat.Time)),
        Rights = new(
            """
            SELECT p.name, d.class_desc, SCHEMA_NAME(o.schema_id), COALESCE(o.name, DB_NAME()), STRING_AGG(d.permission_name, ', '), d.state_desc
            FROM sys.database_permissions d JOIN sys.database_principals p ON p.principal_id = d.grantee_principal_id LEFT JOIN sys.objects o ON d.class = 1 AND o.object_id = d.major_id
            WHERE d.major_id >= 0 GROUP BY p.name, d.class_desc, o.schema_id, o.name, d.state_desc ORDER BY 1, 2, 3, 4
            """,
            new(AdminNames.User),
            new(AdminNames.Kind),
            new(AdminNames.Schema),
            new(AdminNames.Name),
            new(AdminNames.Rights),
            new(AdminNames.State)),
        EndSql = static session => $"KILL {session}",
    };
}
