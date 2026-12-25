// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Stored;

/// <summary>A query that the user stored with a name.</summary>
/// <param name="Name">Name, unique in its folder.</param>
/// <param name="Folder">Folder, or an empty text.</param>
/// <param name="Sql">Script.</param>
/// <param name="Location">Location of the source for which it was written.</param>
/// <param name="Source">Name of that source.</param>
internal sealed record SavedQuery(string Name, string Folder, string Sql, string Location, string Source)
{
    /// <summary>Gets the last values of its parameters.</summary>
    public IReadOnlyList<SavedParameter> Parameters { get; init; } = [];

    /// <summary>Gets the name with its folder.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal string Path => Folder.Length == 0 ? Name : $"{Folder}/{Name}";

    /// <summary>Compares the names of two queries.</summary>
    /// <param name="other">Another query.</param>
    /// <returns>Whether both are the same stored query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsSame(SavedQuery other) => Path.Equals(other.Path, StringComparison.OrdinalIgnoreCase);
}
