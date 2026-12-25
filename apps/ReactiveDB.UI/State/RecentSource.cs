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
    /// <summary>Value of <see cref="Extra"/> for a file that refuses changes.</summary>
    internal const string ReadOnly = "read-only";

    /// <summary>Gets a value indicating whether this is a server.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsServer => Adapter.Length != 0;

    /// <summary>Gets a value indicating whether this is a file that refuses changes.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsReadOnly => !IsServer && Extra == ReadOnly;

    /// <summary>Gets the display name.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal string Name => IsServer ? $"{Adapter} · {(Database.Length == 0 ? Location : Database)}" : $"{Path.GetFileName(Location)}{Remark}";

    /// <summary>Gets the location with everything that tells two entries of the same server apart.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal string Place => IsServer ? $"{Location}:{Port}{Part(User)}{Part(Extra.Replace(";", ", ", StringComparison.Ordinal))}" : Location;

    /// <summary>Gets the remark behind the name of a file.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    private string Remark => IsReadOnly ? " (read-only)" : string.Empty;

    /// <summary>Separates a part from the text before it.</summary>
    /// <param name="text">Part.</param>
    /// <returns>The part with a comma before it, or an empty string.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Part(string text) => text.Length == 0 ? string.Empty : $", {text}";
}
