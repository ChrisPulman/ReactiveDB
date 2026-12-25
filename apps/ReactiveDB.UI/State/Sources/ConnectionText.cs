// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Sources;

/// <summary>Reads and writes connection strings of .NET providers and connection addresses such as <c>postgresql://user@host/database</c>.</summary>
internal static class ConnectionText
{
    /// <summary>Setting of SQLite that tells how a file is opened.</summary>
    private const string FileMode = "Mode";

    /// <summary>Usual port of PostgreSQL.</summary>
    private const string PostgreSqlPort = "5432";

    /// <summary>Host setting of PostgreSQL.</summary>
    private const string Host = "Host";

    /// <summary>Server setting of MySQL and SQL Server.</summary>
    private const string Server = "Server";

    /// <summary>Address setting of SQL Server.</summary>
    private const string DataSource = "Data Source";

    /// <summary>Port setting.</summary>
    private const string Port = "Port";

    /// <summary>Database setting of PostgreSQL and MySQL.</summary>
    private const string Database = "Database";

    /// <summary>Database setting of SQL Server.</summary>
    private const string Catalog = "Initial Catalog";

    /// <summary>User setting of PostgreSQL.</summary>
    private const string PostgreSqlUser = "Username";

    /// <summary>User setting of MySQL and SQL Server.</summary>
    private const string UserId = "User ID";

    /// <summary>Password setting.</summary>
    private const string Password = "Password";

    /// <summary>Encryption setting of PostgreSQL and MySQL.</summary>
    private const string SslMode = "SSL Mode";

    /// <summary>Certificate authority setting of PostgreSQL.</summary>
    private const string PostgreSqlAuthority = "Root Certificate";

    /// <summary>Certificate authority setting of MySQL.</summary>
    private const string MySqlAuthority = "SslCa";

    /// <summary>Encryption setting of SQL Server.</summary>
    private const string Encrypt = "Encrypt";

    /// <summary>Certificate setting of SQL Server.</summary>
    private const string Trust = "Trust Server Certificate";

    /// <summary>Connection time limit of PostgreSQL.</summary>
    private const string PostgreSqlConnectLimit = "Timeout";

    /// <summary>Connection time limit of MySQL.</summary>
    private const string MySqlConnectLimit = "Connection Timeout";

    /// <summary>Connection time limit of SQL Server.</summary>
    private const string SqlServerConnectLimit = "Connect Timeout";

    /// <summary>Statement time limit of PostgreSQL and SQL Server.</summary>
    private const string CommandLimit = "Command Timeout";

    /// <summary>Statement time limit of MySQL.</summary>
    private const string MySqlCommandLimit = "Default Command Timeout";

    /// <summary>Prefix of an address of SQL Server.</summary>
    private const string Tcp = "tcp:";

    /// <summary>Settings that only SQL Server has.</summary>
    private static readonly string[] SqlServerNames = [Catalog, DataSource, Encrypt, Trust, "TrustServerCertificate", "Integrated Security", "Trusted_Connection", "MultipleActiveResultSets"];

    /// <summary>Settings that only PostgreSQL has.</summary>
    private static readonly string[] PostgreSqlNames = [Host, PostgreSqlUser];

    /// <summary>Settings that name a file of SQLite.</summary>
    private static readonly string[] FileNames = ["Filename", DataSource, "DataSource"];

    /// <summary>Settings that only MySQL has beside a server name.</summary>
    private static readonly string[] MySqlNames = [Port, "Uid", SslMode, "SslMode"];

    /// <summary>Reads a connection string or address that the user copied from another program.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="preferred">Adapter to use when the text suits several, or null.</param>
    /// <param name="unused">Receives the names of settings that this application does not use.</param>
    /// <returns>The server, or a file of SQLite.</returns>
    /// <exception cref="InputException">The text is not a connection string.</exception>
    internal static ServerAddress Parse(string text, ProviderDialect? preferred, ICollection<string> unused)
    {
        var trimmed = text.Trim();
        trimmed = trimmed.Length > 1 && trimmed[0] is '"' or '\'' && trimmed[^1] == trimmed[0] ? trimmed[1..^1] : trimmed;
        try
        {
            return ConnectionAddress.IsAddress(trimmed) ? ConnectionAddress.Parse(trimmed, unused) : ReadPairs(trimmed, preferred, unused);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or KeyNotFoundException)
        {
            throw new InputException($"{ConnectionAddress.Expected} {ErrorText.For(error)}");
        }
    }

    /// <summary>Reads the connection string of an adapter.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="text">Connection string.</param>
    /// <returns>The server. Settings without a field of their own are kept as additional ones.</returns>
    internal static ServerAddress Read(ProviderDialect dialect, string text)
    {
        var values = new DbConnectionStringBuilder { ConnectionString = text };
        var isReadOnly = values.TryGetValue(ForeignSettings.ReadOnly, out var protects) && string.Equals(protects.ToString(), bool.TrueString, StringComparison.OrdinalIgnoreCase);
        _ = values.Remove(ForeignSettings.ReadOnly);
        var details = dialect switch
        {
            _ when dialect == ProviderDialect.PostgreSql => ReadPostgreSql(new(values.ConnectionString)),
            _ when dialect == ProviderDialect.MySql => ReadMySql(new(values.ConnectionString)),
            _ => ReadSqlServer(new(values.ConnectionString)),
        };
        return new(dialect, details with { IsReadOnly = isReadOnly });
    }

    /// <summary>Separates the port from the address of a SQL Server, which other programs write as <c>server,1433</c>.</summary>
    /// <param name="server">Address.</param>
    /// <param name="port">Port of an address without one.</param>
    /// <returns>The name of the server, with its instance, and the port.</returns>
    internal static (string Host, int Port) Locate(string server, int port)
    {
        var address = server.StartsWith(Tcp, StringComparison.OrdinalIgnoreCase) ? server[Tcp.Length..] : server;
        var comma = address.LastIndexOf(',');
        return comma < 0
            ? (address, port)
            : (address[..comma].TrimEnd(), int.TryParse(address.AsSpan(comma + 1), CultureInfo.InvariantCulture, out var number) ? number : port);
    }

    /// <summary>Writes a complete connection string without passwords, which other programs understand.</summary>
    /// <param name="address">Server.</param>
    /// <returns>The connection string.</returns>
    internal static string Write(ServerAddress address)
    {
        var (dialect, details) = address;
        var parts = new DbConnectionStringBuilder();
        if (dialect == ProviderDialect.SqlServer)
        {
            parts[DataSource] = ProviderText.SqlServerSource(details);
            Add(parts, Catalog, details.Database);
            Add(parts, UserId, details.User);
        }
        else
        {
            var isMySql = dialect == ProviderDialect.MySql;
            parts[isMySql ? Server : Host] = details.Host;
            parts[Port] = details.Port;
            Add(parts, Database, details.Database);
            Add(parts, isMySql ? UserId : PostgreSqlUser, details.User);
        }

        var values = new DbConnectionStringBuilder { ConnectionString = Settings(address) };
        _ = values.Remove(ForeignSettings.ReadOnly);
        return values.Count == 0 ? parts.ConnectionString : $"{parts.ConnectionString};{values.ConnectionString}";
    }

    /// <summary>Writes the settings beside the address, the account and the database, without passwords.</summary>
    /// <param name="address">Server.</param>
    /// <returns>Settings that <see cref="Read"/> understands, or an empty string.</returns>
    internal static string Settings(ServerAddress address)
    {
        var (dialect, details) = address;
        var values = new DbConnectionStringBuilder { ConnectionString = ProviderText.WithoutSecrets(details.Extra) };
        if (dialect == ProviderDialect.SqlServer)
        {
            WriteSqlServer(values, details);
        }
        else
        {
            WriteOthers(values, details, dialect == ProviderDialect.MySql);
        }

        if (details.IsReadOnly)
        {
            values[ForeignSettings.ReadOnly] = true;
        }

        return values.ConnectionString;
    }

    /// <summary>Reads names with values.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="preferred">Adapter to use when the text suits several, or null.</param>
    /// <param name="unused">Receives the names of settings that this application does not use.</param>
    /// <returns>The server, or a file of SQLite.</returns>
    /// <exception cref="InputException">The text names no server.</exception>
    private static ServerAddress ReadPairs(string text, ProviderDialect? preferred, ICollection<string> unused)
    {
        var values = ForeignSettings.ReadSpaced(text) ?? new DbConnectionStringBuilder { ConnectionString = text };
        if (values.Count == 0)
        {
            throw new InputException(ConnectionAddress.Expected);
        }

        if (FileOf(values) is { } file)
        {
            return ConnectionAddress.OfFile(file, values.TryGetValue(FileMode, out var mode) && Is(mode, "ReadOnly"));
        }

        var dialect = DialectOf(values, preferred);
        var address = Read(dialect, ForeignSettings.Translate(dialect, values, unused));
        return address.Details.Host.Length == 0 ? throw new InputException(ConnectionAddress.Expected) : address;
    }

    /// <summary>Recognizes the adapter of a connection string.</summary>
    /// <param name="values">Settings.</param>
    /// <param name="preferred">Adapter to use when the text suits several, or null.</param>
    /// <returns>The adapter.</returns>
    private static ProviderDialect DialectOf(DbConnectionStringBuilder values, ProviderDialect? preferred)
    {
        if (HasAny(values, PostgreSqlNames))
        {
            return ProviderDialect.PostgreSql;
        }

        if (HasAny(values, SqlServerNames) || (values.TryGetValue(Server, out var server) && server.ToString()!.AsSpan().ContainsAny(',', '\\')))
        {
            return ProviderDialect.SqlServer;
        }

        if (values.TryGetValue(Port, out var port) && Is(port, PostgreSqlPort))
        {
            return ProviderDialect.PostgreSql;
        }

        return HasAny(values, MySqlNames) ? ProviderDialect.MySql : preferred ?? ProviderDialect.MySql;
    }

    /// <summary>Compares a setting.</summary>
    /// <param name="value">Value of the setting.</param>
    /// <param name="expected">Word.</param>
    /// <returns>Whether they are equal without regard to case.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Is(object value, string expected) => expected.Equals(value.ToString(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds the file of a connection string for SQLite.</summary>
    /// <param name="values">Settings.</param>
    /// <returns>Path, or null for the connection string of a server.</returns>
    private static string? FileOf(DbConnectionStringBuilder values)
    {
        foreach (var name in FileNames)
        {
            if (values.TryGetValue(name, out var value)
                && value.ToString() is { } path
                && (values.ContainsKey(FileMode) || SourceFactory.SqliteExtensions.Contains(Path.GetExtension(path))))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>Reports whether one of several settings exists.</summary>
    /// <param name="values">Settings.</param>
    /// <param name="names">Setting names.</param>
    /// <returns>Whether one exists.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasAny(DbConnectionStringBuilder values, string[] names) => Array.Exists(names, values.ContainsKey);

    /// <summary>Reads PostgreSQL settings.</summary>
    /// <param name="values">Settings.</param>
    /// <returns>The server.</returns>
    private static ServerDetails ReadPostgreSql(NpgsqlConnectionStringBuilder values)
    {
        ServerEncryption? encryption = values.SslMode switch
        {
            Npgsql.SslMode.Prefer => ServerEncryption.Automatic,
            Npgsql.SslMode.Disable => ServerEncryption.None,
            Npgsql.SslMode.Require => ServerEncryption.Required,
            Npgsql.SslMode.VerifyFull => ServerEncryption.Verified,
            _ => null,
        };
        var details = new ServerDetails(values.Host ?? string.Empty, values.Port, values.Database ?? string.Empty, values.Username ?? string.Empty, values.Password ?? string.Empty, string.Empty)
        {
            Encryption = encryption ?? ServerEncryption.Automatic,
            Authority = values.RootCertificate ?? string.Empty,
            ConnectSeconds = values.ShouldSerialize(PostgreSqlConnectLimit) ? values.Timeout : null,
            CommandSeconds = Limit(values.ShouldSerialize(CommandLimit), values.CommandTimeout),
        };
        return details with { Extra = Rest(values, encryption is not null, [Host, Port, Database, PostgreSqlUser, Password, PostgreSqlAuthority, PostgreSqlConnectLimit, CommandLimit]) };
    }

    /// <summary>Reads MySQL settings.</summary>
    /// <param name="values">Settings.</param>
    /// <returns>The server.</returns>
    private static ServerDetails ReadMySql(MySqlConnectionStringBuilder values)
    {
        ServerEncryption? encryption = values.SslMode switch
        {
            MySqlSslMode.Preferred => ServerEncryption.Automatic,
            MySqlSslMode.None => ServerEncryption.None,
            MySqlSslMode.Required => ServerEncryption.Required,
            MySqlSslMode.VerifyFull => ServerEncryption.Verified,
            _ => null,
        };
        var details = new ServerDetails(values.Server, (int)values.Port, values.Database, values.UserID, values.Password, string.Empty)
        {
            Encryption = encryption ?? ServerEncryption.Automatic,
            Authority = values.SslCa,
            ConnectSeconds = values.ContainsKey(MySqlConnectLimit) ? (int)values.ConnectionTimeout : null,
            CommandSeconds = Limit(values.ContainsKey(MySqlCommandLimit), (int)values.DefaultCommandTimeout),
        };
        return details with { Extra = Rest(values, encryption is not null, [Server, Port, Database, UserId, Password, MySqlAuthority, MySqlConnectLimit, MySqlCommandLimit]) };
    }

    /// <summary>Reads SQL Server settings.</summary>
    /// <param name="values">Settings.</param>
    /// <returns>The server.</returns>
    private static ServerDetails ReadSqlServer(SqlConnectionStringBuilder values)
    {
        var encryption = ServerEncryption.Automatic;
        if (values.ShouldSerialize(Encrypt) || values.ShouldSerialize(Trust))
        {
            var isTrusted = values.TrustServerCertificate ? ServerEncryption.Required : ServerEncryption.Verified;
            encryption = SqlConnectionEncryptOption.Optional.Equals(values.Encrypt) ? ServerEncryption.None : isTrusted;
        }

        var (host, port) = Locate(values.DataSource, ProviderDialect.SqlServer.DefaultPort);
        var details = new ServerDetails(host, port, values.InitialCatalog, values.UserID, values.Password, string.Empty)
        {
            Encryption = encryption,
            ConnectSeconds = values.ShouldSerialize(SqlServerConnectLimit) ? values.ConnectTimeout : null,
            CommandSeconds = Limit(values.ShouldSerialize(CommandLimit), values.CommandTimeout),
        };
        return details with
        {
            Extra = Rest(values, true, [DataSource, Catalog, UserId, Password, Encrypt, Trust, SqlServerConnectLimit, CommandLimit, "Integrated Security"]),
        };
    }

    /// <summary>Writes a time limit, of which zero means none.</summary>
    /// <param name="isSet">Whether the text has the setting.</param>
    /// <param name="seconds">Seconds.</param>
    /// <returns>The limit, or null for none.</returns>
    private static int? Limit(bool isSet, int seconds) => isSet && seconds > 0 ? seconds : null;

    /// <summary>Keeps the settings that have no field of their own.</summary>
    /// <param name="values">Settings, which are changed.</param>
    /// <param name="hasEncryption">Whether a field shows the encryption.</param>
    /// <param name="names">Settings with a field.</param>
    /// <returns>The other settings.</returns>
    private static string Rest(DbConnectionStringBuilder values, bool hasEncryption, ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            _ = values.Remove(name);
        }

        if (hasEncryption)
        {
            _ = values.Remove(SslMode);
        }

        // The name of this application is always sent.
        _ = values.Remove("Application Name");

        // Providers write names in different ways, which would make equal settings look different.
        return new DbConnectionStringBuilder { ConnectionString = values.ConnectionString }.ConnectionString;
    }

    /// <summary>Adds a setting that has a value.</summary>
    /// <param name="values">Settings.</param>
    /// <param name="name">Setting.</param>
    /// <param name="value">Value.</param>
    private static void Add(DbConnectionStringBuilder values, string name, string value)
    {
        if (value.Length != 0)
        {
            values[name] = value;
        }
    }

    /// <summary>Writes the settings of PostgreSQL and MySQL.</summary>
    /// <param name="values">Receives the settings.</param>
    /// <param name="details">Server.</param>
    /// <param name="isMySql">Whether the server is MySQL.</param>
    private static void WriteOthers(DbConnectionStringBuilder values, ServerDetails details, bool isMySql)
    {
        var mode = details.Encryption switch
        {
            ServerEncryption.None => isMySql ? "None" : "Disable",
            ServerEncryption.Required => isMySql ? "Required" : "Require",
            ServerEncryption.Verified => "VerifyFull",
            _ => string.Empty,
        };
        Add(values, SslMode, mode);
        Add(values, isMySql ? MySqlAuthority : PostgreSqlAuthority, details.Authority);
        Add(values, isMySql ? MySqlConnectLimit : PostgreSqlConnectLimit, Text(details.ConnectSeconds));
        Add(values, isMySql ? MySqlCommandLimit : CommandLimit, Text(details.CommandSeconds));
    }

    /// <summary>Writes the settings of SQL Server.</summary>
    /// <param name="values">Receives the settings.</param>
    /// <param name="details">Server.</param>
    private static void WriteSqlServer(DbConnectionStringBuilder values, ServerDetails details)
    {
        if (details.Encryption is not ServerEncryption.Automatic)
        {
            values[Encrypt] = details.Encryption is not ServerEncryption.None;
            values[Trust] = details.Encryption is ServerEncryption.Required;
        }

        Add(values, SqlServerConnectLimit, Text(details.ConnectSeconds));
        Add(values, CommandLimit, Text(details.CommandSeconds));
    }

    /// <summary>Formats a time limit.</summary>
    /// <param name="seconds">Seconds, or null.</param>
    /// <returns>The text, or an empty string.</returns>
    private static string Text(int? seconds) => seconds?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
}
