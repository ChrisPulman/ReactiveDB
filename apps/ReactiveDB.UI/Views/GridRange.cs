// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>A rectangular cell selection.</summary>
/// <param name="AnchorRow">Row where selection began.</param>
/// <param name="AnchorColumn">Column where selection began.</param>
/// <param name="Row">Current row.</param>
/// <param name="Column">Current column.</param>
internal readonly record struct GridRange(int AnchorRow, int AnchorColumn, int Row, int Column)
{
    /// <summary>Gets the first row.</summary>
    internal int Top => Math.Min(AnchorRow, Row);

    /// <summary>Gets the last row.</summary>
    internal int Bottom => Math.Max(AnchorRow, Row);

    /// <summary>Gets the first column.</summary>
    internal int Left => Math.Min(AnchorColumn, Column);

    /// <summary>Gets the last column.</summary>
    internal int Right => Math.Max(AnchorColumn, Column);

    /// <summary>Reports whether a cell is selected.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether the cell is inside the range.</returns>
    internal bool Contains(int row, int column) => row >= Top && row <= Bottom && column >= Left && column <= Right;

    /// <summary>Moves the current cell.</summary>
    /// <param name="row">New row.</param>
    /// <param name="column">New column.</param>
    /// <param name="extend">Whether to keep the anchor.</param>
    /// <returns>The new range.</returns>
    internal GridRange MoveTo(int row, int column, bool extend) => extend ? this with { Row = row, Column = column } : new(row, column, row, column);

    /// <summary>Limits the range to existing cells.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of visible columns.</param>
    /// <returns>The range, or the first cell when there is none.</returns>
    internal GridRange Within(int rows, int columns)
    {
        var lastRow = Math.Max(0, rows - 1);
        var lastColumn = Math.Max(0, columns - 1);
        return new(Math.Min(AnchorRow, lastRow), Math.Min(AnchorColumn, lastColumn), Math.Min(Row, lastRow), Math.Min(Column, lastColumn));
    }
}
