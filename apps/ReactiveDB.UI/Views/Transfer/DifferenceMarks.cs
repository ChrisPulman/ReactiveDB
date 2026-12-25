// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Marks changed cells and rows that only the right side has. The first column names the kind of every row.</summary>
/// <param name="rows">Shown differences.</param>
internal sealed class DifferenceMarks(DifferenceRows rows) : IGridMarks
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public CellMark Cell(int row, int column) => rows.Find(row)?.Changed is { } changed && changed[column] ? CellMark.Changed : CellMark.Normal;

    /// <inheritdoc/>
    public RowMark Row(int row) => rows.Kind(row) is DifferenceKind.Added ? RowMark.New : RowMark.Normal;
}
