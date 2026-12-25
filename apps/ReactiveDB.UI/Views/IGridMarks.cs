// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Tells a grid which cells and rows have unsaved changes. It is asked for each visible cell in each frame, so answers must be quick.</summary>
internal interface IGridMarks
{
    /// <summary>Gets the state of a cell.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the result.</param>
    /// <returns>The state.</returns>
    CellMark Cell(int row, int column);

    /// <summary>Gets the state of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The state.</returns>
    RowMark Row(int row);
}
