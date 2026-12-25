// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A read of one relation described without SQL.</summary>
/// <param name="Table">Relation definition.</param>
/// <param name="Filters">Conditions that must all hold.</param>
/// <param name="Sort">Sort keys. The dialect adds the row key so that pages never overlap.</param>
/// <param name="Find">Text searched in every column, or null.</param>
internal sealed record TableQuery(TableModel Table, IReadOnlyList<ColumnFilter> Filters, IReadOnlyList<SortColumn> Sort, string? Find = null)
{
    /// <summary>Gets the columns to return in order, or null for every column. Conditions can use the others too.</summary>
    internal IReadOnlyList<ColumnModel>? Shown { get; init; }
}
