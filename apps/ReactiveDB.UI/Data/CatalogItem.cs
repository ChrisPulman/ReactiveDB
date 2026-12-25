// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>One catalog entry returned by a data source.</summary>
/// <param name="Kind">Entry role.</param>
/// <param name="Name">Exact name.</param>
/// <param name="Schema">Owning schema, when the source has schemas.</param>
/// <param name="Detail">Type or other short description.</param>
/// <param name="Database">Owning attached catalog, when it is not the primary one.</param>
internal sealed record CatalogItem(CatalogKind Kind, string Name, string? Schema = null, string? Detail = null, string? Database = null)
{
    /// <summary>Gets a value indicating whether the entry can be expanded.</summary>
    internal bool HasChildren => Kind is not CatalogKind.Column;

    /// <summary>Gets a value indicating whether rows can be selected from the entry.</summary>
    internal bool IsRelation => Kind is CatalogKind.Table or CatalogKind.View;
}
