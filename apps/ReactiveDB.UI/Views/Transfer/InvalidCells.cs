// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Marks the values of a preview that do not fit their type.</summary>
/// <param name="cells">Whether the value is wrong, by row and column.</param>
internal sealed class InvalidCells(bool[][] cells) : IGridMarks
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public CellMark Cell(int row, int column) => row < cells.Length && column < cells[row].Length && cells[row][column] ? CellMark.Invalid : CellMark.Normal;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public RowMark Row(int row) => RowMark.Normal;
}
