// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Sources;

/// <summary>A server with the settings to connect to it.</summary>
/// <param name="Dialect">Adapter.</param>
/// <param name="Details">Settings, which can include a password.</param>
internal sealed record ServerAddress(ProviderDialect Dialect, ServerDetails Details)
{
    /// <summary>Restores the address of a saved connection.</summary>
    /// <param name="saved">Saved connection.</param>
    /// <param name="password">Password, or an empty string.</param>
    /// <returns>The address, or null when the adapter is unknown.</returns>
    internal static ServerAddress? From(SavedConnection saved, string password) => DialectOf(saved.Adapter) is { } dialect
        ? new(dialect, new(saved.Host, saved.Port, saved.Database, saved.User, password, saved.Extra)
        {
            Label = saved.Name,
            Encryption = saved.Encryption,
            Authority = saved.Authority,
            ConnectSeconds = saved.ConnectSeconds,
            CommandSeconds = saved.CommandSeconds,
            IsReadOnly = saved.IsReadOnly,
        })
        : null;

    /// <summary>Restores the address of a recent server.</summary>
    /// <param name="recent">Recent server.</param>
    /// <returns>The address without a password, or null when the adapter is unknown.</returns>
    internal static ServerAddress? From(RecentSource recent)
    {
        if (DialectOf(recent.Adapter) is not { } dialect)
        {
            return null;
        }

        var details = ConnectionText.Read(dialect, recent.Extra).Details;
        return new(dialect, details with { Host = recent.Location, Port = recent.Port, Database = recent.Database, User = recent.User });
    }

    /// <summary>Finds an adapter.</summary>
    /// <param name="name">Adapter name.</param>
    /// <returns>The adapter, or null.</returns>
    internal static ProviderDialect? DialectOf(string name)
    {
        foreach (var dialect in ProviderDialect.Servers)
        {
            if (dialect.Name == name)
            {
                return dialect;
            }
        }

        return null;
    }

    /// <summary>Describes the server for the list of recent sources, without a password.</summary>
    /// <returns>The recent source.</returns>
    internal RecentSource ToRecent() =>
        new(Dialect.Name, Details.Host, Details.Port, Details.Database, Details.User, ConnectionText.Settings(this));

    /// <summary>Describes the server for the saved connections, without a password.</summary>
    /// <param name="name">Name chosen by the user.</param>
    /// <param name="keepsPassword">Whether the operating system keeps the password.</param>
    /// <returns>The saved connection.</returns>
    internal SavedConnection ToSaved(string name, bool keepsPassword) => new(
        name,
        Dialect.Name,
        Details.Host,
        Details.Port,
        Details.Database,
        Details.User,
        ProviderText.WithoutSecrets(Details.Extra),
        Details.Encryption,
        Details.Authority,
        Details.ConnectSeconds,
        Details.CommandSeconds,
        Details.IsReadOnly,
        keepsPassword);
}
