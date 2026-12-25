// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Hub;

/// <summary>A table that the user selected for the combined sources.</summary>
/// <param name="Source">Source that owns it.</param>
/// <param name="Item">Catalog entry in that source.</param>
/// <param name="Name">Name in queries.</param>
internal sealed record HubChoice(IDataSession Source, CatalogItem Item, string Name)
{
    /// <summary>Reports whether two choices mean the same table, whatever its name in queries is.</summary>
    /// <param name="other">Other choice.</param>
    /// <returns>Whether the table is the same.</returns>
    internal bool IsSameTable(HubChoice other) => ReferenceEquals(Source, other.Source)
        && Item.Name == other.Item.Name
        && Item.Schema == other.Item.Schema
        && string.Equals(Item.Database, other.Item.Database, StringComparison.OrdinalIgnoreCase);
}
