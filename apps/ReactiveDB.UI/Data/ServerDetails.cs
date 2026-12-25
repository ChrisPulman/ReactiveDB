// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Values entered to reach a database server.</summary>
/// <param name="Host">Host name or address.</param>
/// <param name="Port">TCP port.</param>
/// <param name="Database">Initial database, or empty.</param>
/// <param name="User">User name, or empty for the provider default.</param>
/// <param name="Password">Password, which is never stored.</param>
/// <param name="Extra">Additional provider settings in connection string form. The other values take precedence.</param>
internal sealed record ServerDetails(string Host, int Port, string Database, string User, string Password, string Extra)
{
    /// <summary>Gets the name that the user gave the connection, or empty to show the name of the database.</summary>
    internal string Label { get; init; } = string.Empty;

    /// <summary>Gets how the connection is protected.</summary>
    internal ServerEncryption Encryption { get; init; }

    /// <summary>Gets a file with the certificate authorities to trust, or empty for those of the system. SQL Server has no such setting.</summary>
    internal string Authority { get; init; } = string.Empty;

    /// <summary>Gets the seconds to wait for a connection, or null for the default.</summary>
    internal int? ConnectSeconds { get; init; }

    /// <summary>Gets the seconds after which the server stops a statement, or null to wait until it finishes or is canceled.</summary>
    internal int? CommandSeconds { get; init; }

    /// <summary>Gets a value indicating whether changes are refused.</summary>
    internal bool IsReadOnly { get; init; }

    /// <summary>Gets a location that is safe to display.</summary>
    internal string Location => Database.Length == 0 ? $"{Host}:{Port}" : $"{Host}:{Port}/{Database}";
}
