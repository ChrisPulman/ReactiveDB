// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Views;

/// <summary>Shows a grid which cells and rows of an edited table are not saved.</summary>
/// <param name="buffer">Unsaved changes, which are also the rows of the grid.</param>
internal sealed class EditMarks(EditBuffer buffer) : IGridMarks
{
    /// <inheritdoc/>
    public CellMark Cell(int row, int column)
    {
        if (buffer.Edit(row) is not { IsDeleted: false } edit)
        {
            return CellMark.Normal;
        }

        if (buffer.Error(row, column) is not null)
        {
            return CellMark.Invalid;
        }

        return edit.Changes(column) ? CellMark.Changed : CellMark.Normal;
    }

    /// <inheritdoc/>
    public RowMark Row(int row) => buffer.Edit(row) switch
    {
        null => RowMark.Normal,
        { IsDeleted: true } => RowMark.Deleted,
        { Original: null } => RowMark.New,
        _ => RowMark.Normal,
    };
}
