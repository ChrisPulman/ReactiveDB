// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads sequences from catalog rows with normalized column names.</summary>
internal static class SequenceRow
{
    /// <summary>Creates a sequence from its row.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="row">Catalog row.</param>
    /// <param name="definition">SQL that recreates it, or null.</param>
    /// <returns>The sequence.</returns>
    internal static SequenceDetails Read(CatalogItem item, IReadOnlyDictionary<string, object?> row, string? definition) => new(
        item,
        CatalogRow.Large(row, "start_value") ?? Int128.One,
        CatalogRow.Large(row, "increment_by") ?? Int128.One,
        CatalogRow.Large(row, "min_value") ?? Int128.One,
        CatalogRow.Large(row, "max_value") ?? long.MaxValue,
        CatalogRow.Flag(row, "cycle"),
        CatalogRow.Large(row, "last_value"),
        CatalogRow.Text(row, "owner"),
        definition);
}
