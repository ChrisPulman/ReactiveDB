// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Sources;

/// <summary>Reads connection addresses such as <c>postgresql://user:password@host:5432/database?sslmode=require</c>.</summary>
internal static class ConnectionAddress
{
    /// <summary>Explains what a connection string looks like.</summary>
    internal const string Expected = "This is not a connection string. Examples are Host=server;Database=shop;Username=ann and postgresql://ann@server/shop.";

    /// <summary>Prefix of addresses for Java programs.</summary>
    private const string Java = "jdbc:";

    /// <summary>Start of the address of a SQLite file.</summary>
    private const string SqliteFile = "sqlite:";

    /// <summary>What stands between the start and the path of a file on this computer.</summary>
    private const string LocalHost = "///";

    /// <summary>Parts of a name with a value.</summary>
    private const int PairLength = 2;

    /// <summary>Reports whether a text is an address and not a list of settings.</summary>
    /// <param name="text">Copied text.</param>
    /// <returns>Whether it is an address.</returns>
    internal static bool IsAddress(string text) =>
        text.Contains("://", StringComparison.Ordinal) || WithoutPrefix(text).StartsWith(SqliteFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads an address.</summary>
    /// <param name="text">Address.</param>
    /// <param name="unused">Receives the names of settings that this application does not use.</param>
    /// <returns>The server.</returns>
    /// <exception cref="InputException">The address is not complete or its type is unknown.</exception>
    internal static ServerAddress Parse(string text, ICollection<string> unused)
    {
        var address = WithoutPrefix(text);
        if (address.StartsWith(SqliteFile, StringComparison.OrdinalIgnoreCase))
        {
            return ReadSqlite(address[SqliteFile.Length..]);
        }

        var settings = address.IndexOf(';', StringComparison.Ordinal);
        if (!Uri.TryCreate(settings < 0 ? address : address[..settings], UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            throw new InputException(Expected);
        }

        // Some programs name their driver after the database, such as mysql+pymysql.
        var dialect = DialectOf(uri.Scheme.Split('+')[0]) ?? throw new InputException($"Addresses that start with {uri.Scheme}:// are not supported. {Expected}");
        var values = new DbConnectionStringBuilder { ConnectionString = settings < 0 ? string.Empty : address[(settings + 1)..] };
        ReadQuery(values, uri.Query);
        return new(dialect, Combine(uri, dialect, ConnectionText.Read(dialect, ForeignSettings.Translate(dialect, values, unused)).Details));
    }

    /// <summary>Describes a SQLite file.</summary>
    /// <param name="path">Path.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <returns>The file in place of a server.</returns>
    internal static ServerAddress OfFile(string path, bool isReadOnly) =>
        new(ProviderDialect.Sqlite, new(path, 0, string.Empty, string.Empty, string.Empty, string.Empty) { IsReadOnly = isReadOnly });

    /// <summary>Removes what programs write before an address.</summary>
    /// <param name="text">Copied text, such as a line of a settings file or the address for a Java program.</param>
    /// <returns>The address.</returns>
    private static string WithoutPrefix(string text)
    {
        var name = text.IndexOf('=', StringComparison.Ordinal);
        var address = name >= 0 && name < text.IndexOf(':', StringComparison.Ordinal) ? text[(name + 1)..].Trim().Trim('"', '\'') : text;
        return address.StartsWith(Java, StringComparison.OrdinalIgnoreCase) ? address[Java.Length..] : address;
    }

    /// <summary>Reads the address of a SQLite file.</summary>
    /// <param name="address">Address after its type, such as <c>///shop.db</c> or <c>/data/shop.db</c>.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InputException">The address has no path.</exception>
    private static ServerAddress ReadSqlite(string address)
    {
        var path = address.Split('?')[0];
        path = Uri.UnescapeDataString(path.StartsWith(LocalHost, StringComparison.Ordinal) ? path[LocalHost.Length..] : path);
        return path.Length == 0 || path[0] == ':' ? throw new InputException("This connection string names no file.") : OfFile(path, false);
    }

    /// <summary>Adds the parts of an address to its settings.</summary>
    /// <param name="uri">Address.</param>
    /// <param name="dialect">Adapter.</param>
    /// <param name="settings">Settings after the address.</param>
    /// <returns>The server.</returns>
    private static ServerDetails Combine(Uri uri, ProviderDialect dialect, ServerDetails settings)
    {
        var account = uri.UserInfo.Split(':', PairLength);
        var database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        return settings with
        {
            Host = uri.Host.Trim('[', ']'),
            Port = uri.Port > 0 ? uri.Port : dialect.DefaultPort,
            Database = database.Length == 0 ? settings.Database : database,
            User = account[0].Length == 0 ? settings.User : Uri.UnescapeDataString(account[0]),
            Password = account.Length > 1 ? Uri.UnescapeDataString(account[1]) : settings.Password,
        };
    }

    /// <summary>Finds the adapter of an address.</summary>
    /// <param name="scheme">First part of the address.</param>
    /// <returns>The adapter, or null.</returns>
    private static ProviderDialect? DialectOf(string scheme) => scheme switch
    {
        "postgres" or "postgresql" => ProviderDialect.PostgreSql,
        "mysql" or "mariadb" => ProviderDialect.MySql,
        "sqlserver" or "mssql" => ProviderDialect.SqlServer,
        _ => null,
    };

    /// <summary>Reads the settings after a question mark.</summary>
    /// <param name="values">Receives the settings.</param>
    /// <param name="query">Text that starts with a question mark, or an empty string.</param>
    private static void ReadQuery(DbConnectionStringBuilder values, string query)
    {
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', PairLength);
            if (pair.Length < PairLength)
            {
                continue;
            }

            values[pair[0]] = Uri.UnescapeDataString(pair[1]);
        }
    }
}
