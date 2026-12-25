// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Sources;

/// <summary>A server connection that the user saved. It never holds a password.</summary>
/// <param name="Name">Name chosen by the user.</param>
/// <param name="Adapter">Adapter name.</param>
/// <param name="Host">Server name or address.</param>
/// <param name="Port">Port.</param>
/// <param name="Database">Database, or empty for the default one.</param>
/// <param name="User">User, or empty.</param>
/// <param name="Extra">Additional provider settings without secrets.</param>
/// <param name="Encryption">How the connection is protected.</param>
/// <param name="Authority">File with the certificate authorities to trust, or empty.</param>
/// <param name="ConnectSeconds">Seconds to wait for a connection, or null for the default.</param>
/// <param name="CommandSeconds">Seconds after which a statement is stopped, or null for no limit.</param>
/// <param name="IsReadOnly">Whether changes are refused.</param>
/// <param name="KeepsPassword">Whether the operating system keeps the password.</param>
internal sealed record SavedConnection(
    string Name,
    string Adapter,
    string Host,
    int Port,
    string Database = "",
    string User = "",
    string Extra = "",
    ServerEncryption Encryption = ServerEncryption.Automatic,
    string Authority = "",
    int? ConnectSeconds = null,
    int? CommandSeconds = null,
    bool IsReadOnly = false,
    bool KeepsPassword = false)
{
    /// <summary>Gets a location without the account.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal string Location => Database.Length == 0 ? $"{Host}:{Port}" : $"{Host}:{Port}/{Database}";
}
