// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>An entry discovered in a data source.</summary>
/// <param name="Kind">Entry kind.</param>
/// <param name="Name">Exact catalog name.</param>
/// <param name="Schema">Containing schema, or null when the source has none.</param>
/// <param name="Detail">Type or description shown beside the name.</param>
/// <param name="Database">Attached catalog, or null for the primary catalog.</param>
internal sealed record CatalogItem(CatalogKind Kind, string Name, string? Schema = null, string? Detail = null, string? Database = null)
{
    /// <summary>Gets the table that owns a column, key, index or trigger, or null.</summary>
    internal string? Owner { get; init; }

    /// <summary>Gets the kind of entries inside a folder.</summary>
    internal CatalogKind Contents { get; init; }

    /// <summary>Gets the facts shown beside a column.</summary>
    internal ColumnTraits Traits { get; init; }

    /// <summary>Gets the number of rows from the catalog, or null when the source does not know it.</summary>
    internal long? Rows { get; init; }

    /// <summary>Gets a value indicating whether the number of rows is an estimate of the server.</summary>
    internal bool IsEstimate { get; init; }

    /// <summary>Gets a value indicating whether the entry belongs to a catalog that cannot be changed.</summary>
    internal bool IsReadOnly { get; init; }

    /// <summary>Gets what the source calls a special kind of entry, such as MATERIALIZED VIEW or PROCEDURE, or null.</summary>
    internal string? Subtype { get; init; }

    /// <summary>Gets the arguments that tell functions of one name apart, or null when the name is enough.</summary>
    internal string? Arguments { get; init; }

    /// <summary>Gets a value indicating whether the source did not name the entry, so that its name only describes it.</summary>
    internal bool IsUnnamed { get; init; }

    /// <summary>Gets a value indicating whether the entry can be expanded.</summary>
    internal bool HasChildren => Kind is CatalogKind.Source or CatalogKind.Database or CatalogKind.Schema or CatalogKind.Folder || IsRelation;

    /// <summary>Gets a value indicating whether rows can be selected from the entry.</summary>
    internal bool IsRelation => Kind is CatalogKind.Table or CatalogKind.View;
}
