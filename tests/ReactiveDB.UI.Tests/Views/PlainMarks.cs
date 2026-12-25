// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Marks one changed cell, one invalid cell, a new row and a deleted row.</summary>
internal sealed class PlainMarks : IGridMarks
{
    /// <summary>Row marked as new.</summary>
    private const int NewRow = 1;

    /// <summary>Row marked as deleted.</summary>
    private const int DeletedRow = 2;

    /// <summary>Gets the number of answers.</summary>
    internal int Requests { get; private set; }

    /// <inheritdoc/>
    public CellMark Cell(int row, int column)
    {
        Requests++;
        return (row, column) switch
        {
            (0, 0) => CellMark.Changed,
            (0, 1) => CellMark.Invalid,
            _ => CellMark.Normal,
        };
    }

    /// <inheritdoc/>
    public RowMark Row(int row) => row switch
    {
        NewRow => RowMark.New,
        DeletedRow => RowMark.Deleted,
        _ => RowMark.Normal,
    };
}
