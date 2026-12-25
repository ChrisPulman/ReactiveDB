// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One ReactiveDB database of a session at its newest state.</summary>
/// <param name="Name">Attachment name, or null for the database of the session.</param>
/// <param name="IsReadOnly">Whether changes are refused.</param>
/// <param name="Query">Queries one snapshot, so that all facts belong together.</param>
internal sealed record CatalogDatabase(string? Name, bool IsReadOnly, CatalogQuery Query)
{
    /// <summary>Creates the entry of a database.</summary>
    /// <param name="name">Attachment name, or null for the database of the session.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <param name="snapshot">Committed state.</param>
    /// <returns>The database.</returns>
    internal static CatalogDatabase From(string? name, bool isReadOnly, DatabaseSnapshot snapshot) =>
        new(name, isReadOnly, (sql, _, cancellationToken) => snapshot.QuerySql(sql, cancellationToken));
}
