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
    /// <summary>Name that servers show for the connections of this application.</summary>
    internal const string Application = "ReactiveDB";

    /// <summary>Seconds to wait for another SQLite writer.</summary>
    private const int LockSeconds = 5;

    /// <summary>Seconds to wait for a server that does not answer.</summary>
    private const int ConnectSeconds = 15;

    /// <summary>Seconds that a server has to confirm a cancellation before the connection is given up.</summary>
    private const int CancelSeconds = 10;

    /// <summary>Milliseconds in one second.</summary>
    private const int Milliseconds = 1000;

    /// <summary>PostgreSQL startup option that makes every transaction refuse changes.</summary>
    private const string PostgreSqlReadOnly = "-c default_transaction_read_only=on";

    /// <summary>Common name of the connection pool setting.</summary>
    private const string Pooling = "Pooling";

    /// <summary>Settings that hold secrets.</summary>
    private static readonly string[] Secrets =
    [
        "Password", "Pwd", "PSW", "Certificate Password", "CertificatePassword", "SSL Password", "SslPassword", "Passfile", "Access Token",
    ];

    /// <summary>Creates a connection string for a local SQLite file.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether a missing file is created.</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <returns>The connection string.</returns>
    internal static string Sqlite(string path, bool create, bool readOnly = false)
    {
        var existing = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite;
        return new SqliteConnectionStringBuilder { DataSource = path, Mode = create ? SqliteOpenMode.ReadWriteCreate : existing, DefaultTimeout = LockSeconds }.ConnectionString;
    }

    /// <summary>Creates a PostgreSQL connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    internal static string PostgreSql(ServerDetails server)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            ApplicationName = Application,
            IncludeErrorDetail = true,
            Timeout = ConnectSeconds,
            CommandTimeout = 0,
            CancellationTimeout = CancelSeconds * Milliseconds,
        };
        Extend(builder, server.Extra);
        builder.Host = server.Host;
        builder.Port = server.Port;
        Assign(server.Database, value => builder.Database = value);
        Assign(server.User, value => builder.Username = value);
        Assign(server.Password, value => builder.Password = value);
        Assign(server.Authority, value => builder.RootCertificate = value);
        builder.Timeout = server.ConnectSeconds ?? builder.Timeout;
        builder.CommandTimeout = server.CommandSeconds ?? builder.CommandTimeout;
        builder.SslMode = server.Encryption switch
        {
            ServerEncryption.None => SslMode.Disable,
            ServerEncryption.Required => SslMode.Require,
            ServerEncryption.Verified => SslMode.VerifyFull,
            _ => builder.SslMode,
        };
        if (server.IsReadOnly)
        {
            builder.Options = $"{builder.Options} {PostgreSqlReadOnly}".TrimStart();
        }

        return builder.ConnectionString;
    }

    /// <summary>Creates a MySQL connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    internal static string MySql(ServerDetails server)
    {
        var builder = new MySqlConnectionStringBuilder { ApplicationName = Application, ConnectionTimeout = ConnectSeconds, DefaultCommandTimeout = 0, CancellationTimeout = CancelSeconds };
        Extend(builder, server.Extra);
        builder.Server = server.Host;
        builder.Port = (uint)server.Port;

        // Scripts can use @variables, edits count matched rows, and dates without a day or month can be read.
        builder.AllowUserVariables = true;
        builder.UseAffectedRows = false;
        builder.AllowZeroDateTime = true;
        Assign(server.Database, value => builder.Database = value);
        Assign(server.User, value => builder.UserID = value);
        Assign(server.Password, value => builder.Password = value);
        Assign(server.Authority, value => builder.SslCa = value);
        builder.ConnectionTimeout = (uint?)server.ConnectSeconds ?? builder.ConnectionTimeout;
        builder.DefaultCommandTimeout = (uint?)server.CommandSeconds ?? builder.DefaultCommandTimeout;
        builder.SslMode = server.Encryption switch
        {
            ServerEncryption.None => MySqlSslMode.None,
            ServerEncryption.Required => MySqlSslMode.Required,
            ServerEncryption.Verified => MySqlSslMode.VerifyFull,
            _ => builder.SslMode,
        };
        return builder.ConnectionString;
    }

    /// <summary>Writes the address of a SQL Server.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>Name and port, or only the name of an instance such as <c>server\SQLEXPRESS</c>, whose port the server tells.</returns>
    internal static string SqlServerSource(ServerDetails server) =>
        server.Host.Contains('\\', StringComparison.Ordinal) && server.Port == ProviderDialect.SqlServer.DefaultPort ? server.Host : $"{server.Host},{server.Port}";

    /// <summary>Creates a SQL Server connection string.</summary>
    /// <param name="server">Connection form values.</param>
    /// <returns>The connection string.</returns>
    /// <exception cref="ArgumentException">A certificate authority was given, which SQL Server connections cannot use.</exception>
    internal static string SqlServer(ServerDetails server)
    {
        if (server.Authority.Length != 0)
        {
            throw new ArgumentException("SQL Server connections trust the certificate authorities of this computer. Leave the authority file empty.", nameof(server));
        }

        var builder = new SqlConnectionStringBuilder { ApplicationName = Application, ConnectTimeout = ConnectSeconds, CommandTimeout = 0 };
        Extend(builder, server.Extra);
        builder.DataSource = SqlServerSource(server);
        Assign(server.Database, value => builder.InitialCatalog = value);
        Assign(server.User, value => builder.UserID = value);
        Assign(server.Password, value => builder.Password = value);
        builder.IntegratedSecurity = server.User.Length == 0;
        builder.ConnectTimeout = server.ConnectSeconds ?? builder.ConnectTimeout;
        builder.CommandTimeout = server.CommandSeconds ?? builder.CommandTimeout;
        if (server.Encryption is not ServerEncryption.Automatic)
        {
            builder.Encrypt = server.Encryption is ServerEncryption.None ? SqlConnectionEncryptOption.Optional : SqlConnectionEncryptOption.Mandatory;
            builder.TrustServerCertificate = server.Encryption is ServerEncryption.Required;
        }

        if (server.IsReadOnly)
        {
            builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        }

        return builder.ConnectionString;
    }

    /// <summary>Creates settings for a connection that keeps its state and is really closed at the end.</summary>
    /// <param name="text">Connection string.</param>
    /// <returns>The settings without a pool.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Dedicated(string text) => new DbConnectionStringBuilder { ConnectionString = text, [Pooling] = false }.ConnectionString;

    /// <summary>Creates settings for storing rows, on a connection of its own because temporary tables and settings end with it.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="text">Connection string.</param>
    /// <returns>Settings with which PostgreSQL reads every time as UTC.</returns>
    internal static string Storing(ProviderDialect dialect, string text) => dialect == ProviderDialect.PostgreSql
        ? new NpgsqlConnectionStringBuilder(text) { Timezone = "UTC", Pooling = false }.ConnectionString
        : Dedicated(text);

    /// <summary>Selects another database of the same server.</summary>
    /// <param name="dialect">Adapter of a server.</param>
    /// <param name="text">Connection string.</param>
    /// <param name="database">Database.</param>
    /// <returns>The connection string with the same account and options.</returns>
    internal static string WithDatabase(ProviderDialect dialect, string text, string database)
    {
        if (dialect == ProviderDialect.PostgreSql)
        {
            return new NpgsqlConnectionStringBuilder(text) { Database = database }.ConnectionString;
        }

        return dialect == ProviderDialect.MySql
            ? new MySqlConnectionStringBuilder(text) { Database = database }.ConnectionString
            : new SqlConnectionStringBuilder(text) { InitialCatalog = database }.ConnectionString;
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

    /// <summary>Applies additional settings over the defaults.</summary>
    /// <param name="builder">Provider settings.</param>
    /// <param name="extra">Settings in connection string form.</param>
    /// <exception cref="ArgumentException">The text has another form, or the provider refuses a setting.</exception>
    private static void Extend(DbConnectionStringBuilder builder, string extra)
    {
        foreach (var (name, value) in ReadExtra(extra))
        {
            try
            {
                builder[name] = value;
            }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException or FormatException or OverflowException or InvalidCastException)
            {
                throw new ArgumentException($"The additional setting '{name}' is not known, or its value is not possible.", error);
            }
        }
    }

    /// <summary>Reads additional settings.</summary>
    /// <param name="extra">Names and values.</param>
    /// <returns>The settings in their order.</returns>
    /// <exception cref="ArgumentException">The text has another form.</exception>
    private static List<(string Name, string Value)> ReadExtra(string extra)
    {
        var settings = new List<(string Name, string Value)>();
        try
        {
            var values = new DbConnectionStringBuilder { ConnectionString = extra };
            foreach (string name in values.Keys)
            {
                settings.Add((name, $"{values[name]}"));
            }
        }
        catch (ArgumentException error)
        {
            throw new ArgumentException("Write the additional settings as names and values, separated by semicolons, for example Pooling=False.", error);
        }

        return settings;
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
