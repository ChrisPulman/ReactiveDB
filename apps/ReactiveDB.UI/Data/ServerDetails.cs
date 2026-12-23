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
/// <param name="Extra">Additional provider settings in connection string form.</param>
internal sealed record ServerDetails(string Host, int Port, string Database, string User, string Password, string Extra)
{
    /// <summary>Gets a location that is safe to display.</summary>
    internal string Location => Database.Length == 0 ? $"{Host}:{Port}" : $"{Host}:{Port}/{Database}";
}
