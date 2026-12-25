// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Views;

/// <summary>Cells to copy.</summary>
/// <param name="Source">Rows.</param>
/// <param name="Top">First row.</param>
/// <param name="Bottom">Last row.</param>
/// <param name="Columns">Columns of the result in display order, without hidden ones.</param>
/// <param name="Style">Text format.</param>
internal sealed record CopyRequest(IRowSource Source, int Top, int Bottom, int[] Columns, CopyStyle Style)
{
    /// <summary>Gets the table name for INSERT statements, as it is written in SQL.</summary>
    internal string Table { get; init; } = "table_name";

    /// <summary>Gets the dialect for INSERT statements, or null for standard SQL.</summary>
    internal ISqlDialect? Dialect { get; init; }

    /// <summary>Gets the number of cells.</summary>
    internal long Cells => (Bottom - Top + 1L) * Columns.Length;
}
