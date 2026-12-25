// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>A source that can be opened again. Passwords are never included.</summary>
/// <param name="Adapter">Server adapter name, or an empty string for a path.</param>
/// <param name="Location">Local path or host name.</param>
/// <param name="Port">Server port.</param>
/// <param name="Database">Initial database.</param>
/// <param name="User">User name.</param>
/// <param name="Extra">Additional settings without secrets.</param>
internal sealed record RecentSource(string Adapter, string Location, int Port = 0, string Database = "", string User = "", string Extra = "")
{
    /// <summary>Gets a value indicating whether this is a server.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsServer => Adapter.Length != 0;

    /// <summary>Gets the display name.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal string Name => IsServer ? $"{Adapter} · {(Database.Length == 0 ? Location : Database)}" : Path.GetFileName(Location);
}
