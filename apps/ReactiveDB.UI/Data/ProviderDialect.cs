// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace ReactiveDB.UI.Data;

/// <summary>Everything that differs between relational adapters, composed from their live database entry points.</summary>
/// <param name="Name">Adapter name.</param>
/// <param name="Connect">Creates a database from a connection string.</param>
/// <param name="Build">Creates a connection string from server details.</param>
/// <param name="SchemaSql">Lists schema names in one column.</param>
/// <param name="Tables">Lists relations in a schema.</param>
/// <param name="Columns">Lists columns of a relation, given its table and schema.</param>
/// <param name="Quote">Quotes one identifier.</param>
/// <param name="Types">Column types for imported tables.</param>
/// <param name="DefaultPort">Server port, or zero for a local file.</param>
/// <param name="KeepsOffsets">Whether timestamps keep their offset instead of being converted to UTC.</param>
internal sealed record ProviderDialect(
    string Name,
    Func<string, RelationalDatabase> Connect,
    Func<ServerDetails, string> Build,
    string SchemaSql,
    Func<RelationalDatabase, string, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> Tables,
    Func<RelationalDatabase, string, string, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> Columns,
    Func<string, string> Quote,
    SqlTypeNames Types,
    int DefaultPort,
    bool KeepsOffsets)
{
    /// <summary>Standard PostgreSQL port.</summary>
    private const int PostgreSqlPort = 5432;

    /// <summary>Standard MySQL port.</summary>
    private const int MySqlPort = 3306;

    /// <summary>Standard SQL Server port.</summary>
    private const int SqlServerPort = 1433;

    /// <summary>SQLite integer affinity.</summary>
    private const string SqliteInteger = "INTEGER";

    /// <summary>SQLite text affinity.</summary>
    private const string SqliteText = "TEXT";

    /// <summary>Gets the SQLite adapter.</summary>
    internal static ProviderDialect Sqlite { get; } = new(
        "SQLite",
        static text => SqliteLive.Connect(() => new SqliteConnection(text)),
        static server => ProviderText.Sqlite(server.Host, false),
        "SELECT name FROM pragma_database_list ORDER BY seq",
        SqliteLive.TablesAsync,
        SqliteLive.ColumnsAsync,
        static name => SqlName.Quote(name, '"', '"'),
        new(SqliteInteger, SqliteInteger, SqliteInteger, "REAL", "NUMERIC", SqliteText, "BLOB", SqliteText, SqliteText, SqliteText, SqliteText, SqliteText),
        0,
        false);

    /// <summary>Gets the PostgreSQL adapter.</summary>
    internal static ProviderDialect PostgreSql { get; } = new(
        "PostgreSQL",
        static text => PostgreSqlLive.Connect(() => new NpgsqlConnection(text)),
        ProviderText.PostgreSql,
        "SELECT schema_name FROM information_schema.schemata WHERE schema_name NOT LIKE 'pg\\_%' AND schema_name <> 'information_schema' ORDER BY schema_name",
        PostgreSqlLive.TablesAsync,
        PostgreSqlLive.ColumnsAsync,
        static name => SqlName.Quote(name, '"', '"'),
        new("boolean", "integer", "bigint", "double precision", "numeric", "text", "bytea", "uuid", "date", "time", "timestamp", "timestamptz"),
        PostgreSqlPort,
        false);

    /// <summary>Gets the MySQL adapter, which also accepts MariaDB servers.</summary>
    internal static ProviderDialect MySql { get; } = new(
        "MySQL",
        static text => MySqlLive.Connect(() => new MySqlConnection(text)),
        ProviderText.MySql,
        "SELECT SCHEMA_NAME FROM information_schema.SCHEMATA WHERE SCHEMA_NAME NOT IN ('information_schema','performance_schema','mysql','sys') ORDER BY SCHEMA_NAME",
        MySqlLive.TablesAsync,
        MySqlLive.ColumnsAsync,
        static name => SqlName.Quote(name, '`', '`'),
        new("BOOLEAN", "INT", "BIGINT", "DOUBLE", "DECIMAL(65,10)", "LONGTEXT", "LONGBLOB", "CHAR(36)", "DATE", "TIME(6)", "DATETIME(6)", "DATETIME(6)"),
        MySqlPort,
        false);

    /// <summary>Gets the SQL Server adapter.</summary>
    internal static ProviderDialect SqlServer { get; } = new(
        "SQL Server",
        static text => SqlServerLive.Connect(() => new SqlConnection(text)),
        ProviderText.SqlServer,
        "SELECT s.name FROM sys.schemas AS s WHERE s.name = 'dbo' OR EXISTS (SELECT 1 FROM sys.objects AS o WHERE o.schema_id = s.schema_id AND o.type IN ('U','V')) ORDER BY s.name",
        SqlServerLive.TablesAsync,
        SqlServerLive.ColumnsAsync,
        static name => SqlName.Quote(name, '[', ']'),
        new("bit", "int", "bigint", "float", "decimal(38,10)", "nvarchar(max)", "varbinary(max)", "uniqueidentifier", "date", "time", "datetime2", "datetimeoffset"),
        SqlServerPort,
        true);

    /// <summary>Gets the server adapters in display order.</summary>
    internal static IReadOnlyList<ProviderDialect> Servers { get; } = [PostgreSql, MySql, SqlServer];

    /// <summary>Converts a value to the form that its declared column stores without loss.</summary>
    /// <param name="value">Portable value.</param>
    /// <returns>The value to bind.</returns>
    internal object Convert(object value) => value switch
    {
        DateTime time when KeepsOffsets => CellText.Format(time),
        DateTime time => DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
        DateTimeOffset time when !KeepsOffsets => time.ToUniversalTime(),
        _ => value,
    };
}
