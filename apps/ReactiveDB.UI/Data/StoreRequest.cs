// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>Where and how typed rows are stored.</summary>
/// <param name="Table">Destination table. Its kind is always a table.</param>
/// <param name="Mode">Treatment of the destination.</param>
/// <param name="Columns">Destination columns in row order. The type is used when a table is created.</param>
/// <param name="Key">Key columns: the primary key of a new table, or the columns that detect an existing row.</param>
/// <param name="Conflict">Treatment of an existing key.</param>
internal sealed record StoreRequest(
    CatalogItem Table,
    StoreMode Mode,
    IReadOnlyList<ColumnModel> Columns,
    IReadOnlyList<string> Key,
    KeyConflict Conflict = KeyConflict.Stop);
