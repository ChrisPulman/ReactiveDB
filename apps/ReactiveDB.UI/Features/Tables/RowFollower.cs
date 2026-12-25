// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Keeps the selection at a new row. It moves when the source has counted the stored rows above it, or when they become more or fewer.</summary>
/// <param name="grid">Grid.</param>
internal sealed class RowFollower(ResultGrid grid)
{
    /// <summary>Selected cells, and the number of stored rows above the new ones when they were selected.</summary>
    private (GridRange Range, int Stored) _followed;

    /// <summary>Gets a value indicating whether the selection is being moved to the new place of its row.</summary>
    internal bool IsMoving { get; private set; }

    /// <summary>Moves the selection and the input of a cell when their new row has another place.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="editing">Input of the cells, or null.</param>
    internal void Follow(TableRows rows, CellEditing? editing)
    {
        if (rows.IsSaving)
        {
            // Until the changes are forgotten, a stored row is also still a new one.
            return;
        }

        var (range, before) = _followed;
        var stored = rows.Pages.Count;
        var (added, distance) = (range.Row - before, stored - before);
        if (distance != 0 && added >= 0 && IsSelected(range, rows.Rows.Count) && rows.Edits?.Edit(stored + added) is not null)
        {
            IsMoving = true;
            try
            {
                editing?.Follow(added, stored + added);
                grid.Follow(range.AnchorRow < before
                    ? range.MoveTo(stored + added, range.Column, false)
                    : range with { AnchorRow = range.AnchorRow + distance, Row = stored + added });
            }
            finally
            {
                IsMoving = false;
            }
        }

        _followed = (grid.Range, stored);
    }

    /// <summary>Checks whether nothing else was selected. The grid limits a selection to the present rows.</summary>
    /// <param name="range">Cells.</param>
    /// <param name="count">Present number of rows.</param>
    /// <returns>Whether they are still selected.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsSelected(GridRange range, int count) => grid.Range == range || grid.Range == range.Within(count, grid.Columns.Count);
}
