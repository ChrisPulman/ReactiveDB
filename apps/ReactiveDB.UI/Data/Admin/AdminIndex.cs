// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>An index of any source, reduced to what is needed to find superfluous ones.</summary>
/// <param name="Schema">Schema or database.</param>
/// <param name="Table">Indexed table.</param>
/// <param name="Name">Index name, or an empty string for a key without a name.</param>
/// <param name="Parts">Columns or expressions in index order.</param>
/// <param name="IsUnique">Whether it rejects duplicates.</param>
/// <param name="IsKey">Whether it belongs to a primary key or unique constraint and cannot be removed on its own.</param>
internal sealed record AdminIndex(string Schema, string Table, string Name, string[] Parts, bool IsUnique, bool IsKey)
{
    /// <summary>Gets the type and condition of the index. Only equal ones can replace each other.</summary>
    internal string Method { get; init; } = string.Empty;

    /// <summary>Gets the size in bytes, or null when the source does not report it.</summary>
    internal long? Bytes { get; init; }

    /// <summary>Gets a value indicating whether the index only finds rows by all of its columns together. The order of the columns does not matter then, and a longer index is no substitute.</summary>
    internal bool IsLookup { get; init; }
}
