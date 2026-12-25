// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Databases with unique names on a server that an environment variable selects. Without the variable there is no server and a test ends at once.</summary>
internal sealed class CatalogServer : IAsyncDisposable
{
    /// <summary>Variable holding the PostgreSQL connection string.</summary>
    private const string PostgreSqlVariable = "REACTIVEDB_UI_POSTGRES";

    /// <summary>Variable holding the MySQL or MariaDB connection string.</summary>
    private const string MySqlVariable = "REACTIVEDB_UI_MYSQL";

    /// <summary>Variable holding the SQL Server connection string.</summary>
    private const string SqlServerVariable = "REACTIVEDB_UI_SQLSERVER";

    /// <summary>Random characters in a database name.</summary>
    private const int NameLength = 12;

    /// <summary>Connection that creates and drops the databases.</summary>
    private readonly RelationalDatabase _administrator;

    /// <summary>Statements that drop the databases.</summary>
    private readonly string[] _cleanup;

    /// <summary>Initializes a new instance of the <see cref="CatalogServer"/> class.</summary>
    /// <param name="session">Session on the new database.</param>
    /// <param name="name">Name of the new database.</param>
    /// <param name="administrator">Connection that drops the databases.</param>
    /// <param name="cleanup">Statements that drop them.</param>
    private CatalogServer(ProviderSession session, string name, RelationalDatabase administrator, string[] cleanup)
    {
        Session = session;
        Name = name;
        _administrator = administrator;
        _cleanup = cleanup;
    }

    /// <summary>Gets the session on the new database.</summary>
    internal ProviderSession Session { get; }

    /// <summary>Gets the name of the new database. A second MySQL database has the same name and a suffix with a space.</summary>
    internal string Name { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        foreach (var sql in _cleanup)
        {
            _ = await _administrator.ExecuteSqlAsync(sql, null, CancellationToken.None);
        }
    }

    /// <summary>Creates a PostgreSQL database.</summary>
    /// <param name="script">Statements that fill it.</param>
    /// <returns>The server, or null when none is configured.</returns>
    internal static async Task<CatalogServer?> OpenPostgreSqlAsync(string script)
    {
        if (Environment.GetEnvironmentVariable(PostgreSqlVariable) is not { Length: > 0 } text)
        {
            return null;
        }

        var name = UniqueName();
        var administrator = ProviderDialect.PostgreSql.Connect(text);
        _ = await administrator.ExecuteSqlAsync($"CREATE DATABASE {name}", null, CancellationToken.None);
        var own = new NpgsqlConnectionStringBuilder(text) { Database = name }.ConnectionString;
        return await FillAsync(new(new(ProviderDialect.PostgreSql, own, name, name), name, administrator, [$"DROP DATABASE {name} WITH (FORCE)"]), script);
    }

    /// <summary>Creates two MySQL databases.</summary>
    /// <param name="script">Statements that fill them, in which NAME stands for the common part of their names.</param>
    /// <returns>The server, or null when none is configured.</returns>
    internal static async Task<CatalogServer?> OpenMySqlAsync(string script)
    {
        if (Environment.GetEnvironmentVariable(MySqlVariable) is not { Length: > 0 } text)
        {
            return null;
        }

        var name = UniqueName();
        var administrator = ProviderDialect.MySql.Connect(text);
        _ = await administrator.ExecuteSqlAsync($"CREATE DATABASE {name} CHARACTER SET utf8mb4; CREATE DATABASE `{name} 2`", null, CancellationToken.None);
        var own = new MySqlConnectionStringBuilder(text) { Database = name }.ConnectionString;
        string[] cleanup = [$"SET FOREIGN_KEY_CHECKS = 0; DROP DATABASE `{name} 2`; DROP DATABASE {name}"];
        return await FillAsync(new(new(ProviderDialect.MySql, own, name, name), name, administrator, cleanup), script.Replace("NAME", name, StringComparison.Ordinal));
    }

    /// <summary>Creates two SQL Server databases. The second one compares names and text by their bytes.</summary>
    /// <param name="script">Statements that fill them, in which NAME stands for the common part of their names.</param>
    /// <returns>The server, or null when none is configured.</returns>
    internal static async Task<CatalogServer?> OpenSqlServerAsync(string script)
    {
        if (Environment.GetEnvironmentVariable(SqlServerVariable) is not { Length: > 0 } text)
        {
            return null;
        }

        var name = UniqueName();
        var administrator = ProviderDialect.SqlServer.Connect(text);
        _ = await administrator.ExecuteSqlAsync($"CREATE DATABASE {name}; CREATE DATABASE [{name} ]] 2] COLLATE Latin1_General_BIN2", null, CancellationToken.None);
        var own = new SqlConnectionStringBuilder(text) { InitialCatalog = name }.ConnectionString;
        string[] cleanup = [ServerSql.RemoveDatabase(name), ServerSql.RemoveDatabase($"{name} ] 2")];
        return await FillAsync(new(new(ProviderDialect.SqlServer, own, name, name), name, administrator, cleanup), script.Replace("NAME", name, StringComparison.Ordinal));
    }

    /// <summary>Creates a database name.</summary>
    /// <returns>A name that no other test uses.</returns>
    private static string UniqueName() => $"catalog_{RandomNumberGenerator.GetHexString(NameLength, true)}";

    /// <summary>Runs a script and drops the databases when it fails.</summary>
    /// <param name="server">New databases.</param>
    /// <param name="script">Statements.</param>
    /// <returns>The same server.</returns>
    private static async Task<CatalogServer> FillAsync(CatalogServer server, string script)
    {
        try
        {
            _ = await server.Session.ExecuteAsync(script, CancellationToken.None);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }
}
