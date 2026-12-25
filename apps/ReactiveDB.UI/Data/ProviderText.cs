// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace ReactiveDB.UI.Data;

/// <summary>Builds and redacts provider connection strings.</summary>
internal static class ProviderText
{
    /// <summary>Seconds to wait for another SQLite writer.</summary>
    private const int LockSeconds = 5;

    /// <summary>Settings that hold secrets.</summary>
    private static readonly string[] Secrets =
    [
        "Password", "Pwd", "Certificate Password", "CertificatePassword", "SSL Password", "SslPassword", "Passfile", "Access Token",
    ];

    /// <summary>Creates a connection string for a local SQLite file.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether a missing file is created.</param>
    /// <returns>The connection string.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Sqlite(string path, bool create) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
        DefaultTimeout = LockSeconds,
    }.ConnectionString;

    /// <summary>Creates a PostgreSQL connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    internal static string PostgreSql(ServerDetails server)
    {
        var builder = new NpgsqlConnectionStringBuilder(server.Extra) { Host = server.Host, Port = server.Port, CommandTimeout = 0 };
        Assign(server.Database, value => builder.Database = value);
        Assign(server.User, value => builder.Username = value);
        Assign(server.Password, value => builder.Password = value);
        return builder.ConnectionString;
    }

    /// <summary>Creates a MySQL connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    internal static string MySql(ServerDetails server)
    {
        var builder = new MySqlConnectionStringBuilder(server.Extra) { Server = server.Host, Port = (uint)server.Port, DefaultCommandTimeout = 0 };
        Assign(server.Database, value => builder.Database = value);
        Assign(server.User, value => builder.UserID = value);
        Assign(server.Password, value => builder.Password = value);
        return builder.ConnectionString;
    }

    /// <summary>Creates a SQL Server connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    internal static string SqlServer(ServerDetails server)
    {
        var builder = new SqlConnectionStringBuilder(server.Extra) { DataSource = $"{server.Host},{server.Port}", CommandTimeout = 0 };
        Assign(server.Database, value => builder.InitialCatalog = value);
        Assign(server.User, value => builder.UserID = value);
        Assign(server.Password, value => builder.Password = value);
        builder.IntegratedSecurity = server.User.Length == 0;
        return builder.ConnectionString;
    }

    /// <summary>Removes passwords from settings before they are shown or stored.</summary>
    /// <param name="text">Connection string.</param>
    /// <returns>The remaining settings.</returns>
    internal static string WithoutSecrets(string text)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = text };
        foreach (var name in Secrets)
        {
            _ = builder.Remove(name);
        }

        return builder.ConnectionString;
    }

    /// <summary>Applies a setting only when it was supplied.</summary>
    /// <param name="value">Form value.</param>
    /// <param name="assign">Setting to change.</param>
    private static void Assign(string value, Action<string> assign)
    {
        if (value.Length != 0)
        {
            assign(value);
        }
    }
}
