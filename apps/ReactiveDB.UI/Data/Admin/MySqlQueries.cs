// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Questions to a MySQL or MariaDB server. The lists cover the selected database, or all of them when none is selected.</summary>
internal static class MySqlQueries
{
    /// <summary>Leaves out the databases of the server itself.</summary>
    private const string OwnDatabases = "('information_schema', 'performance_schema', 'mysql', 'sys')";

    /// <summary>Selects the present database, or all databases of users.</summary>
    private const string Scope = $"t.TABLE_SCHEMA = COALESCE(DATABASE(), t.TABLE_SCHEMA) AND t.TABLE_SCHEMA NOT IN {OwnDatabases}";

    /// <summary>Hint for MySQL, whose joined texts otherwise end after 1,024 characters. MariaDB reads it as a comment.</summary>
    private const string LongTexts = "/*+ SET_VAR(group_concat_max_len = 1000000) */";

    /// <summary>Finds the computer of the present account, which stands behind the last separator, because names can contain it.</summary>
    private const string OwnHost = "SUBSTRING_INDEX(CURRENT_USER(), '@', -1)";

    /// <summary>Counters of MariaDB.</summary>
    private const string MariaStatus = "information_schema.GLOBAL_STATUS";

    /// <summary>State of the own session on MariaDB.</summary>
    private const string MariaSession = "information_schema.SESSION_STATUS";

    /// <summary>Counters of MySQL.</summary>
    private const string MyStatus = "performance_schema.global_status";

    /// <summary>State of the own session on MySQL.</summary>
    private const string MySession = "performance_schema.session_status";

    /// <summary>Gets the queries for MariaDB. Its list of rights on the server leaves out roles.</summary>
    internal static ServerQueries MariaDb { get; } = Create(
        MariaStatus,
        MariaSession,
        "UNION ALL SELECT DISTINCT CONCAT('''', ROLE_NAME, '''@'''''), NULL, NULL, NULL, NULL, NULL, NULL FROM information_schema.APPLICABLE_ROLES",
        new(
            """
            SELECT LOWER(VARIABLE_NAME), GLOBAL_VALUE, NOT GLOBAL_VALUE <=> DEFAULT_VALUE, DEFAULT_VALUE, VARIABLE_COMMENT,
                CASE WHEN READ_ONLY = 'YES' THEN 'Restart of the server' WHEN VARIABLE_SCOPE = 'GLOBAL' THEN 'SET GLOBAL' ELSE 'SET in each session or SET GLOBAL' END
            FROM information_schema.SYSTEM_VARIABLES WHERE VARIABLE_SCOPE <> 'SESSION ONLY' ORDER BY 1
            """,
            new(AdminNames.Name),
            new(AdminNames.Value, AdminFormat.Id),
            new("Changed", AdminFormat.YesNo),
            new(AdminNames.Default, AdminFormat.Id),
            new(AdminNames.Description),
            new("Changed by")),
        Waits(
            """
            SELECT r.trx_mysql_thread_id, b.trx_mysql_thread_id, r.trx_wait_started, LEFT(r.trx_query, 4000), LEFT(b.trx_query, 4000), w.requested_lock_id
            FROM information_schema.INNODB_LOCK_WAITS w JOIN information_schema.INNODB_TRX r ON r.trx_id = w.requesting_trx_id JOIN information_schema.INNODB_TRX b ON b.trx_id = w.blocking_trx_id
            ORDER BY 3
            """));

    /// <summary>Gets the queries for MySQL 8 or later.</summary>
    internal static ServerQueries MySql { get; } = Create(
        MyStatus,
        MySession,
        string.Empty,
        new(
            "SELECT VARIABLE_NAME, VARIABLE_VALUE FROM performance_schema.global_variables ORDER BY 1",
            new(AdminNames.Name),
            new(AdminNames.Value, AdminFormat.Id)),
        Waits("SELECT waiting_pid, blocking_pid, wait_started, waiting_query, blocking_query, CONCAT(locked_table, ' ', waiting_lock_mode) FROM sys.innodb_lock_waits ORDER BY 3"));

    /// <summary>Creates the query for waiting sessions.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>The query with its titles.</returns>
    private static AdminQuery Waits(string sql) => new(
        sql,
        new(AdminNames.Session, AdminFormat.Id),
        new(AdminNames.BlockedBy, AdminFormat.Id),
        new("Waiting since", AdminFormat.Time),
        new(AdminNames.Statement),
        new("Statement of the other session"),
        new("Lock"));

    /// <summary>Creates the queries that both servers share.</summary>
    /// <param name="status">Table with the counters.</param>
    /// <param name="session">Table with the state of the own session.</param>
    /// <param name="roles">Query that adds roles to the accounts, or an empty string.</param>
    /// <param name="settings">Query for settings.</param>
    /// <param name="locks">Query for waiting sessions.</param>
    /// <returns>All queries.</returns>
    private static ServerQueries Create(string status, string session, string roles, AdminQuery settings, AdminQuery locks) =>
        new(ServerFacts(status, session), Tables(), Indexes(), IndexParts(), Health(status), settings)
        {
            Databases = Databases(),
            Sessions = Sessions(),
            Locks = locks,
            Statements = Statements(),
            Accounts = Accounts(roles),
            Rights = Rights(),
            CancelSql = static session => $"KILL QUERY {session}",
            EndSql = static session => $"KILL {session}",
        };

    /// <summary>Creates the query for databases.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Databases() => new(
        $"""
        SELECT s.SCHEMA_NAME, SUM(t.DATA_LENGTH + t.INDEX_LENGTH), COUNT(t.TABLE_NAME), s.DEFAULT_CHARACTER_SET_NAME, s.DEFAULT_COLLATION_NAME, s.SCHEMA_NAME <=> DATABASE()
        FROM information_schema.SCHEMATA s LEFT JOIN information_schema.TABLES t ON t.TABLE_SCHEMA = s.SCHEMA_NAME
        WHERE s.SCHEMA_NAME NOT IN {OwnDatabases} GROUP BY 1, 4, 5 ORDER BY 2 DESC, 1
        """,
        new(AdminNames.Name),
        new(AdminNames.Size, AdminFormat.Size),
        new("Tables"),
        new("Character set"),
        new("Sort order"),
        new("Open here", AdminFormat.YesNo));

    /// <summary>Creates the query for sessions.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Sessions() => new(
        """
        SELECT ID, USER, DB, COMMAND, CASE WHEN COMMAND = 'Sleep' THEN NULL ELSE TIME END, LEFT(INFO, 4000), STATE, HOST, TIME
        FROM information_schema.PROCESSLIST WHERE ID <> CONNECTION_ID() ORDER BY COMMAND IN ('Sleep', 'Daemon'), TIME DESC
        """,
        new(AdminNames.Session, AdminFormat.Id),
        new(AdminNames.User),
        new(AdminNames.Database),
        new(AdminNames.State),
        new(AdminNames.Duration, AdminFormat.Seconds),
        new(AdminNames.Statement),
        new("Step"),
        new(AdminNames.Host),
        new("Time in this state", AdminFormat.Seconds));

    /// <summary>Creates the query for the slowest statements.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Statements() => new(
        """
        SELECT DIGEST_TEXT, SCHEMA_NAME, COUNT_STAR, SUM_TIMER_WAIT / 1e12, AVG_TIMER_WAIT / 1e12, MAX_TIMER_WAIT / 1e12, SUM_ROWS_SENT, SUM_ROWS_EXAMINED, SUM_NO_INDEX_USED
        FROM performance_schema.events_statements_summary_by_digest ORDER BY SUM_TIMER_WAIT DESC LIMIT 200
        """,
        new(AdminNames.Statement),
        new(AdminNames.Database),
        new("Runs"),
        new("Total time", AdminFormat.Seconds),
        new("Average time", AdminFormat.Seconds),
        new("Longest time", AdminFormat.Seconds),
        new("Rows returned"),
        new("Rows read"),
        new("Runs without an index"))
    {
        Condition = "SELECT 1 FROM DUAL WHERE @@performance_schema = 1",
        Requirement = "This server does not collect statements. An administrator can set performance_schema = ON in its configuration file and restart it.",
    };

    /// <summary>Creates the query for accounts.</summary>
    /// <param name="roles">Query that adds roles, or an empty string.</param>
    /// <returns>The query.</returns>
    private static AdminQuery Accounts(string roles) => new(
        $"""
        SELECT GRANTEE, MAX(PRIVILEGE_TYPE = 'SUPER'), MAX(PRIVILEGE_TYPE = 'CREATE USER'), MAX(PRIVILEGE_TYPE = 'SELECT'),
            MAX(PRIVILEGE_TYPE = 'INSERT' OR PRIVILEGE_TYPE = 'UPDATE' OR PRIVILEGE_TYPE = 'DELETE'),
            MAX(PRIVILEGE_TYPE = 'PROCESS'), GRANTEE = CONCAT('''', LEFT(CURRENT_USER(), CHAR_LENGTH(CURRENT_USER()) - CHAR_LENGTH({OwnHost}) - 1), '''@''', {OwnHost}, '''')
        FROM information_schema.USER_PRIVILEGES GROUP BY GRANTEE {roles} ORDER BY 1
        """,
        new(AdminNames.User),
        new("Administrator", AdminFormat.YesNo),
        new("Creates users", AdminFormat.YesNo),
        new("Reads everything", AdminFormat.YesNo),
        new("Changes everything", AdminFormat.YesNo),
        new("Sees all sessions", AdminFormat.YesNo),
        new("You", AdminFormat.YesNo));

    /// <summary>Creates the query for the rights of accounts.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Rights() => new(
        $"""
        SELECT {LongTexts} GRANTEE, 'Server', NULL, '*', GROUP_CONCAT(PRIVILEGE_TYPE ORDER BY PRIVILEGE_TYPE SEPARATOR ', '), MAX(IS_GRANTABLE = 'YES')
        FROM information_schema.USER_PRIVILEGES WHERE PRIVILEGE_TYPE <> 'USAGE' GROUP BY GRANTEE
        UNION ALL SELECT GRANTEE, 'Database', NULL, TABLE_SCHEMA, GROUP_CONCAT(PRIVILEGE_TYPE ORDER BY PRIVILEGE_TYPE SEPARATOR ', '), MAX(IS_GRANTABLE = 'YES')
        FROM information_schema.SCHEMA_PRIVILEGES GROUP BY GRANTEE, TABLE_SCHEMA
        UNION ALL SELECT GRANTEE, 'Table', TABLE_SCHEMA, TABLE_NAME, GROUP_CONCAT(PRIVILEGE_TYPE ORDER BY PRIVILEGE_TYPE SEPARATOR ', '), MAX(IS_GRANTABLE = 'YES')
        FROM information_schema.TABLE_PRIVILEGES GROUP BY GRANTEE, TABLE_SCHEMA, TABLE_NAME
        ORDER BY 1, 2, 3, 4
        """,
        new(AdminNames.User),
        new(AdminNames.Kind),
        new(AdminNames.Schema),
        new(AdminNames.Name),
        new(AdminNames.Rights),
        new(AdminNames.MayPassOn, AdminFormat.YesNo));

    /// <summary>Creates the query for facts about the server.</summary>
    /// <param name="status">Table with the counters.</param>
    /// <param name="session">Table with the state of the own session.</param>
    /// <returns>The query.</returns>
    private static AdminQuery ServerFacts(string status, string session) => new(
        $"""
        SELECT VERSION(), DATABASE(), CURRENT_USER(),
            (SELECT CASE WHEN VARIABLE_VALUE = '' THEN 'Not encrypted' ELSE CONCAT('Encrypted, ', VARIABLE_VALUE) END FROM {session} WHERE VARIABLE_NAME = 'Ssl_version'),
            (SELECT SUM(t.DATA_LENGTH + t.INDEX_LENGTH) FROM information_schema.TABLES t WHERE {Scope}),
            CONCAT((SELECT VARIABLE_VALUE FROM {status} WHERE VARIABLE_NAME = 'Threads_connected'), ' of ', @@max_connections),
            (SELECT CAST(VARIABLE_VALUE AS UNSIGNED) FROM {status} WHERE VARIABLE_NAME = 'Threads_running'),
            (SELECT CAST(VARIABLE_VALUE AS UNSIGNED) FROM {status} WHERE VARIABLE_NAME = 'Questions'),
            @@innodb_buffer_pool_size,
            100 * (1 - (SELECT VARIABLE_VALUE FROM {status} WHERE VARIABLE_NAME = 'Innodb_buffer_pool_reads')
                / NULLIF((SELECT VARIABLE_VALUE FROM {status} WHERE VARIABLE_NAME = 'Innodb_buffer_pool_read_requests'), 0)),
            NOW() - INTERVAL (SELECT VARIABLE_VALUE FROM {status} WHERE VARIABLE_NAME = 'Uptime') SECOND, @@read_only, @@character_set_server
        """,
        new("Server version"),
        new(AdminNames.Database),
        new("Connected as"),
        new(AdminNames.Encryption),
        new("Size of the tables", AdminFormat.Size),
        new("Connections"),
        new("Working now"),
        new("Statements since start"),
        new("Memory for data", AdminFormat.Size),
        new("Read from memory", AdminFormat.Percent),
        new("Running since", AdminFormat.Time),
        new("Read-only", AdminFormat.YesNo),
        new("Character set"));

    /// <summary>Creates the query for tables.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Tables() => new(
        $"""
        SELECT t.TABLE_SCHEMA, t.TABLE_NAME, t.TABLE_ROWS, t.DATA_LENGTH + t.INDEX_LENGTH, t.DATA_LENGTH, t.INDEX_LENGTH, t.DATA_FREE, t.ENGINE,
            EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS c WHERE c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME AND c.CONSTRAINT_TYPE = 'PRIMARY KEY'),
            t.TABLE_COLLATION, t.CREATE_TIME, t.UPDATE_TIME
        FROM information_schema.TABLES t WHERE t.TABLE_TYPE = 'BASE TABLE' AND {Scope} ORDER BY 4 DESC, 1, 2
        """,
        new(AdminNames.Schema),
        new(AdminNames.Table),
        new("Estimated rows"),
        new(AdminNames.Size, AdminFormat.Size),
        new("Rows size", AdminFormat.Size),
        new("Index size", AdminFormat.Size),
        new("Unused", AdminFormat.Size),
        new("Engine"),
        new("Primary key", AdminFormat.YesNo),
        new("Sort order"),
        new("Created", AdminFormat.Time),
        new("Changed", AdminFormat.Time));

    /// <summary>Creates the query for indexes.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery Indexes() => new(
        $"""
        SELECT {LongTexts} t.TABLE_SCHEMA, t.TABLE_NAME, t.INDEX_NAME, GROUP_CONCAT(COALESCE(t.COLUMN_NAME, 'expression') ORDER BY t.SEQ_IN_INDEX SEPARATOR ', '),
            MAX(t.NON_UNIQUE) = 0, IF(t.INDEX_NAME = 'PRIMARY', 'Primary key', '{AdminNames.OwnIndex}'), t.INDEX_TYPE, MAX(t.CARDINALITY)
        FROM information_schema.STATISTICS t WHERE {Scope} GROUP BY t.TABLE_SCHEMA, t.TABLE_NAME, t.INDEX_NAME, t.INDEX_TYPE ORDER BY 1, 2, 3
        """,
        new(AdminNames.Schema),
        new(AdminNames.Table),
        new(AdminNames.Index),
        new(AdminNames.Columns),
        new("Unique", AdminFormat.YesNo),
        new(AdminNames.Origin),
        new(AdminNames.Kind),
        new("Different values"));

    /// <summary>Creates the query that index advice needs.</summary>
    /// <returns>The query.</returns>
    private static AdminQuery IndexParts() => new(
        $"""
        SELECT {LongTexts} t.TABLE_SCHEMA, t.TABLE_NAME, t.INDEX_NAME,
            GROUP_CONCAT(CONCAT(COALESCE(t.COLUMN_NAME, CONCAT('expression of ', t.INDEX_NAME)), IF(t.SUB_PART IS NULL, '', CONCAT('(', t.SUB_PART, ')')), IF(t.COLLATION = 'D', ' DESC', ''))
                ORDER BY t.SEQ_IN_INDEX SEPARATOR 0x1F),
            MAX(t.NON_UNIQUE) = 0, t.INDEX_NAME = 'PRIMARY', NULL, t.INDEX_TYPE
        FROM information_schema.STATISTICS t WHERE {Scope} GROUP BY t.TABLE_SCHEMA, t.TABLE_NAME, t.INDEX_NAME, t.INDEX_TYPE
        """);

    /// <summary>Creates the query for metrics.</summary>
    /// <param name="status">Table with the counters.</param>
    /// <returns>The query.</returns>
    private static AdminQuery Health(string status) => new(
        $"""
        SELECT 'connections', VARIABLE_VALUE + 0, @@max_connections FROM {status} WHERE VARIABLE_NAME = 'Threads_connected'
        UNION ALL SELECT 'blocked', VARIABLE_VALUE + 0, 0 FROM {status} WHERE VARIABLE_NAME = 'Innodb_row_lock_current_waits'
        UNION ALL SELECT 'cache', r.VARIABLE_VALUE - d.VARIABLE_VALUE, r.VARIABLE_VALUE + 0 FROM {status} r JOIN {status} d ON d.VARIABLE_NAME = 'Innodb_buffer_pool_reads'
            WHERE r.VARIABLE_NAME = 'Innodb_buffer_pool_read_requests'
        UNION ALL SELECT 'slow', s.VARIABLE_VALUE + 0, q.VARIABLE_VALUE + 0 FROM {status} s JOIN {status} q ON q.VARIABLE_NAME = 'Questions' WHERE s.VARIABLE_NAME = 'Slow_queries'
        UNION ALL SELECT 'engine', COUNT(*), 0 FROM information_schema.TABLES t WHERE t.ENGINE = 'MyISAM' AND {Scope}
        UNION ALL SELECT 'free', SUM(t.DATA_FREE), SUM(t.DATA_LENGTH + t.INDEX_LENGTH + t.DATA_FREE) FROM information_schema.TABLES t WHERE t.ENGINE = 'InnoDB' AND {Scope}
        UNION ALL SELECT 'keys', COUNT(*), 0 FROM information_schema.TABLES t WHERE t.TABLE_TYPE = 'BASE TABLE' AND {Scope}
            AND NOT EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS c WHERE c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME AND c.CONSTRAINT_TYPE = 'PRIMARY KEY')
        """);
}
