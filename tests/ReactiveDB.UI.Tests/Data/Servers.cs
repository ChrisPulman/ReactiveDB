// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Relational sources for tests. SQLite is always available, and servers are used when an environment variable holds their connection string.</summary>
public static class Servers
{
    /// <summary>Adapter that uses a temporary file.</summary>
    internal const string Sqlite = "SQLite";

    /// <summary>Adapter that uses the server in REACTIVEDB_UI_POSTGRES.</summary>
    internal const string PostgreSql = "PostgreSQL";

    /// <summary>Adapter that uses the MySQL or MariaDB server in REACTIVEDB_UI_MYSQL.</summary>
    internal const string MySql = "MySQL";

    /// <summary>Adapter that uses the server in REACTIVEDB_UI_SQLSERVER.</summary>
    internal const string SqlServer = "SQL Server";

    /// <summary>Lists every available adapter, for tests that apply to all of them and call <see cref="OpenAsync"/>.</summary>
    /// <returns>Adapter names.</returns>
    public static IEnumerable<string> All()
    {
        yield return Sqlite;
        foreach (var adapter in Remote())
        {
            if (Setting(adapter) is not null)
            {
                yield return adapter;
            }
        }
    }

    /// <summary>Lists the servers whether or not they are available, for tests that need one, call <see cref="TryOpenAsync"/> and end when it returns null.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Remote() => [PostgreSql, MySql, SqlServer];

    /// <summary>Reports whether an adapter can be used.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Whether it can.</returns>
    internal static bool IsAvailable(string adapter) => adapter is Sqlite || Setting(adapter) is not null;

    /// <summary>Opens an empty database or schema that is removed when the scope is disposed.</summary>
    /// <param name="adapter">Adapter name from <see cref="All"/> or <see cref="Remote"/>.</param>
    /// <returns>The scope, or null when no such server was named.</returns>
    internal static async Task<ServerScope?> TryOpenAsync(string adapter) => IsAvailable(adapter) ? await OpenAsync(adapter) : null;

    /// <summary>Opens an empty database or schema that is removed when the scope is disposed.</summary>
    /// <param name="adapter">Adapter name from <see cref="All"/> or <see cref="Remote"/>.</param>
    /// <returns>The scope.</returns>
    /// <exception cref="InvalidOperationException">No such server was named.</exception>
    internal static async Task<ServerScope> OpenAsync(string adapter)
    {
        if (adapter is Sqlite)
        {
            return await ServerScope.CreateFileAsync();
        }

        var text = Setting(adapter) ?? throw new InvalidOperationException($"No {adapter} server is available. Set its environment variable to a connection string.");
        return adapter switch
        {
            PostgreSql => await ServerScope.CreateSchemaAsync(ProviderDialect.PostgreSql, PostgreSqlDetails(new(text))),
            MySql => await ServerScope.CreateSchemaAsync(ProviderDialect.MySql, MySqlDetails(new(text))),
            _ => await ServerScope.CreateDatabaseAsync(SqlServerDetails(new(text))),
        };
    }

    /// <summary>Reads the address of a PostgreSQL server.</summary>
    /// <param name="server">Connection settings.</param>
    /// <returns>Settings of the application.</returns>
    private static ServerDetails PostgreSqlDetails(NpgsqlConnectionStringBuilder server) =>
        new(server.Host!, server.Port, server.Database ?? string.Empty, server.Username ?? string.Empty, server.Password ?? string.Empty, string.Empty);

    /// <summary>Reads the address of a MySQL server.</summary>
    /// <param name="server">Connection settings.</param>
    /// <returns>Settings of the application.</returns>
    private static ServerDetails MySqlDetails(MySqlConnectionStringBuilder server) =>
        new(server.Server, (int)server.Port, string.Empty, server.UserID, server.Password, string.Empty);

    /// <summary>Reads the address of a SQL Server.</summary>
    /// <param name="server">Connection settings, whose port follows the host after a comma.</param>
    /// <returns>Settings of the application.</returns>
    private static ServerDetails SqlServerDetails(SqlConnectionStringBuilder server)
    {
        var separator = server.DataSource.LastIndexOf(',');
        var port = separator < 0 ? ProviderDialect.SqlServer.DefaultPort : int.Parse(server.DataSource.AsSpan(separator + 1), System.Globalization.CultureInfo.InvariantCulture);
        return new(separator < 0 ? server.DataSource : server.DataSource[..separator], port, string.Empty, server.UserID, server.Password, string.Empty)
        {
            Encryption = server.TrustServerCertificate ? ServerEncryption.Required : ServerEncryption.Automatic,
        };
    }

    /// <summary>Reads the connection string of a server.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>The connection string, or null when the server is not available.</returns>
    private static string? Setting(string adapter)
    {
        var text = Environment.GetEnvironmentVariable(adapter switch
        {
            PostgreSql => "REACTIVEDB_UI_POSTGRES",
            MySql => "REACTIVEDB_UI_MYSQL",
            _ => "REACTIVEDB_UI_SQLSERVER",
        });
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
