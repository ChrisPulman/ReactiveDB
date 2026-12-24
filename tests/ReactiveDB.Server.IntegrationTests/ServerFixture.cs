// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace ReactiveDB.Tests;

/// <summary>Initializes one isolated server database per test process.</summary>
internal sealed partial class ServerFixture
{
    /// <summary>First unprivileged port.</summary>
    private const int MinimumPort = 1024;

    /// <summary>Container database name.</summary>
    private const string DatabaseName = "reactivedb_test";

    /// <summary>Shares initialization across concurrent tests.</summary>
    private static readonly Lazy<Task<ServerFixture>> Shared = new(CreateAsync);

    /// <summary>Initializes a new instance of the <see cref="ServerFixture"/> class.</summary>
    /// <param name="provider">Server kind.</param>
    /// <param name="schema">Default schema.</param>
    /// <param name="database">Live adapter.</param>
    private ServerFixture(string provider, string schema, RelationalDatabase database)
    {
        Provider = provider;
        Schema = schema;
        Database = database;
    }

    /// <summary>Gets the selected server kind.</summary>
    internal string Provider { get; }

    /// <summary>Gets the test schema.</summary>
    internal string Schema { get; }

    /// <summary>Gets the shared adapter.</summary>
    internal RelationalDatabase Database { get; }

    /// <summary>Waits for the seed rows before exposing the database.</summary>
    /// <returns>The initialized fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<ServerFixture> OpenAsync() => Shared.Value;

    /// <summary>Creates fresh tables without replacing existing data.</summary>
    /// <returns>The initialized fixture.</returns>
    /// <exception cref="InvalidOperationException">The server kind is unsupported.</exception>
    private static async Task<ServerFixture> CreateAsync()
    {
        var provider = Required("REACTIVEDB_TEST_SERVER");
        var fixture = provider switch
        {
            "sqlserver" => new ServerFixture(provider, "dbo", LocalDatabase()),
            "postgresql" => new ServerFixture(provider, "public", PostgresDatabase()),
            "mysql" => new ServerFixture(provider, DatabaseName, MySqlDatabase()),
            _ => throw new InvalidOperationException("Unsupported test server."),
        };

        var database = fixture.Database;
        await database.ExecuteAsync(
            static command => command.CommandText = "CREATE TABLE rx_events (id INT PRIMARY KEY, device VARCHAR(128) NOT NULL, reading INT NULL)",
            null,
            CancellationToken.None).ConfigureAwait(false);
        await database.ExecuteAsync(
            static command => command.CommandText = "CREATE TABLE rx_writes (id INT PRIMARY KEY, device VARCHAR(128) NOT NULL, reading INT NULL)",
            null,
            CancellationToken.None).ConfigureAwait(false);
        await database.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO rx_events (id, device, reading) VALUES (1,'alpha',10),(2,'beta',NULL),(3,'gamma',30),(4,'alpha',40),(5,'sensor'' OR 1=1 --',50)",
            null,
            CancellationToken.None).ConfigureAwait(false);
        return fixture;
    }

    /// <summary>Connects to a dedicated SQL Server LocalDB instance.</summary>
    /// <returns>The SQL Server adapter.</returns>
    /// <exception cref="InvalidOperationException">The instance name is invalid.</exception>
    private static RelationalDatabase LocalDatabase()
    {
        const int suffixLength = 32;
        const string prefix = "ReactiveDB_";
        var name = Required("REACTIVEDB_TEST_INSTANCE");
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.Length != prefix.Length + suffixLength || !Guid.TryParseExact(name.AsSpan(prefix.Length), "N", out _))
        {
            throw new InvalidOperationException("Invalid test instance.");
        }

        var connection = new SqlConnectionStringBuilder { DataSource = $@"(localdb)\{name}", InitialCatalog = "tempdb", IntegratedSecurity = true, Pooling = false }.ConnectionString;

        return SqlServerLive.Connect(() => new SqlConnection(connection));
    }

    /// <summary>Connects to the local PostgreSQL container.</summary>
    /// <returns>The PostgreSQL adapter.</returns>
    private static RelationalDatabase PostgresDatabase()
    {
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = Port(),
            Username = "reactivedb",
            Database = DatabaseName,
            Password = Required("REACTIVEDB_TEST_PASSWORD"),
            Pooling = false,
        }.ConnectionString;

        return PostgreSqlLive.Connect(() => new NpgsqlConnection(connection));
    }

    /// <summary>Connects to the local MySQL container.</summary>
    /// <returns>The MySQL adapter.</returns>
    private static RelationalDatabase MySqlDatabase()
    {
        var connection = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Port = Port(),
            UserID = "reactivedb",
            Database = DatabaseName,
            Password = Required("REACTIVEDB_TEST_PASSWORD"),
            Pooling = false,
        }.ConnectionString;

        return MySqlLive.Connect(() => new MySqlConnection(connection));
    }

    /// <summary>Validates the local container port.</summary>
    /// <returns>The mapped port.</returns>
    /// <exception cref="InvalidOperationException">The port is invalid.</exception>
    private static ushort Port() =>
        ushort.TryParse(Required("REACTIVEDB_TEST_PORT"), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port >= MinimumPort
            ? port
            : throw new InvalidOperationException("Invalid loopback port.");

    /// <summary>Reads a required test setting.</summary>
    /// <param name="name">Setting name.</param>
    /// <returns>The configured value.</returns>
    /// <exception cref="InvalidOperationException">The setting is missing.</exception>
    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException($"Missing {name}.");
}
