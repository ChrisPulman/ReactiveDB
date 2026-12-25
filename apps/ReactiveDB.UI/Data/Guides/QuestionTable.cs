// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A table of a question.</summary>
/// <param name="Alias">Name within the question.</param>
/// <param name="Name">Exact name.</param>
/// <param name="Schema">Schema, or null.</param>
/// <param name="Database">Attached database, or null.</param>
internal sealed record QuestionTable(string Alias, string Name, string? Schema = null, string? Database = null)
{
    /// <summary>Gets the columns that connect the table with earlier ones. The first table has none.</summary>
    public IReadOnlyList<QuestionLink> Links { get; init; } = [];

    /// <summary>Gets a value indicating whether rows of the earlier tables stay when this table has nothing that belongs to them.</summary>
    public bool KeepsAll { get; init; }

    /// <summary>Reports whether a catalog entry is this table.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>Whether the names are equal.</returns>
    internal bool Is(CatalogItem item) => item.Name == Name && item.Schema == Schema && item.Database == Database;
}
