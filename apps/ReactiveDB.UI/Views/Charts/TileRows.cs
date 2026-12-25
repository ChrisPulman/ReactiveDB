// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Replaces the rows of a small grid that is read again and again. The selection follows its rows, so that the user never copies another one by mistake.</summary>
internal static class TileRows
{
    /// <summary>Shows other rows with the same columns. Nothing is selected when the current row is gone.</summary>
    /// <param name="grid">Grid that shows the rows.</param>
    /// <param name="list">Its rows.</param>
    /// <param name="rows">Rows that replace them.</param>
    internal static void Replace(ResultGrid grid, RowList list, object?[][] rows)
    {
        var (range, isReleased, count) = (grid.Range, grid.IsReleased, list.Count);
        var (anchor, row) = (Find(list, range.AnchorRow, rows), Find(list, range.Row, rows));
        list.Replace(rows);
        grid.Update();
        if (isReleased || count == 0)
        {
            return;
        }

        if (range.Top == 0 && range.Bottom != 0 && range.Bottom == count - 1 && rows.Length != 0)
        {
            // All rows were selected.
            grid.Follow(0, rows.Length - 1);
            return;
        }

        if (row < 0)
        {
            grid.Release();
            return;
        }

        // Rows that came between the selected ones are not selected with them.
        grid.Follow(anchor - row == range.AnchorRow - range.Row ? anchor : row, row);
    }

    /// <summary>Finds a row among other ones. When its values have changed, the first column names it, provided that no other row has the same name.</summary>
    /// <param name="list">Rows with the searched one.</param>
    /// <param name="place">Its place.</param>
    /// <param name="rows">Other rows.</param>
    /// <returns>The nearest place with the row, or -1 when it is gone.</returns>
    private static int Find(RowList list, int place, object?[][] rows)
    {
        if (list.Row(place) is not { } values)
        {
            return -1;
        }

        var found = FindSame(rows, values, place);
        if (found >= 0)
        {
            return found;
        }

        // The only row of a total stays the same one when its values change.
        if (list.Count == 1 && rows.Length == 1)
        {
            return 0;
        }

        var name = ValueComparer.At(values, 0);
        return name is not null && Count(list, name) == 1 ? FindOnly(rows, name) : -1;
    }

    /// <summary>Finds the row with the same values that is nearest to a place.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="values">Values.</param>
    /// <param name="place">Place.</param>
    /// <returns>Its place, or -1 when there is none.</returns>
    private static int FindSame(object?[][] rows, object?[] values, int place)
    {
        var found = -1;
        for (var index = 0; index < rows.Length; index++)
        {
            var isNearer = found < 0 || Math.Abs(index - place) < Math.Abs(found - place);
            found = isNearer && ValueComparer.SameRow(rows[index], values, values.Length) ? index : found;
        }

        return found;
    }

    /// <summary>Counts the rows with a value in the first column.</summary>
    /// <param name="list">Rows.</param>
    /// <param name="name">Value.</param>
    /// <returns>The number of rows.</returns>
    private static int Count(RowList list, object name)
    {
        var count = 0;
        for (var index = 0; index < list.Count; index++)
        {
            count += ValueComparer.Same(ValueComparer.At(list.Row(index)!, 0), name) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Finds the only row with a value in the first column.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="name">Value.</param>
    /// <returns>Its place, or -1 when there is none or more than one.</returns>
    private static int FindOnly(object?[][] rows, object name)
    {
        var found = -1;
        for (var index = 0; index < rows.Length; index++)
        {
            if (!ValueComparer.Same(ValueComparer.At(rows[index], 0), name))
            {
                continue;
            }

            if (found >= 0)
            {
                return -1;
            }

            found = index;
        }

        return found;
    }
}
