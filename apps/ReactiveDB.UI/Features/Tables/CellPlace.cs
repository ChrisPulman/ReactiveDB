// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>
/// The cell in which the user works, and the position of the list. Both are found again after the table was opened with another structure, although its columns have other positions then.
/// </summary>
internal sealed class CellPlace
{
    /// <summary>Rows with the earlier structure.</summary>
    private readonly TableRows _rows;

    /// <summary>Values of the row, or null when they are not known.</summary>
    private readonly object?[]? _values;

    /// <summary>Position of the row.</summary>
    private readonly int _row;

    /// <summary>Name of the column.</summary>
    private readonly string _column;

    /// <summary>Whether the row is in view.</summary>
    private readonly bool _isVisible;

    /// <summary>Initializes a new instance of the <see cref="CellPlace"/> class.</summary>
    /// <param name="rows">Rows with the earlier structure.</param>
    /// <param name="grid">Grid that shows them.</param>
    private CellPlace(TableRows rows, ResultGrid grid)
    {
        _rows = rows;
        Offset = grid.Offset;
        HasSeveralRows = !grid.IsReleased && grid.Range.Top != grid.Range.Bottom;
        (_row, var column) = grid.Current ?? (-1, -1);
        IsSelected = _row >= 0;
        _column = IsSelected ? rows.Table.Columns[column].Name : string.Empty;
        _values = IsSelected ? rows.Pages.Loaded(_row) : null;
        Key = IsSelected ? rows.KeyAt(_row) : null;
        var (first, last) = grid.VisibleRows;
        _isVisible = _row >= first && _row <= last;
    }

    /// <summary>Gets the position of the list.</summary>
    internal Vector Offset { get; }

    /// <summary>Gets a value indicating whether a row was selected.</summary>
    internal bool IsSelected { get; }

    /// <summary>Gets a value indicating whether more than one row was selected.</summary>
    internal bool HasSeveralRows { get; }

    /// <summary>Gets the key of the row, or null for one that is not known.</summary>
    internal RowKey? Key { get; }

    /// <summary>Remembers the present cell.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="grid">Grid that shows them.</param>
    /// <returns>The place, or null when there are no rows, so that the first one can be selected as soon as there is one.</returns>
    internal static CellPlace? Of(TableRows rows, ResultGrid grid) => grid.Current is null && !grid.IsReleased ? null : new(rows, grid);

    /// <summary>Waits until the first rows of the changed table, and those at the place of the current one, were read or cannot be read.</summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <param name="grid">Grid that still shows the earlier rows.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>Completion of the wait, which never fails.</returns>
    internal static async Task ArriveAsync(TableRows rows, ResultGrid grid, CancellationToken cancellationToken)
    {
        if (grid.Current is { } cell)
        {
            _ = rows.Pages.Row(cell.Row);
        }

        await rows.Pages.ArriveAsync().WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Finds the row.</summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <returns>Its position, or the earlier one while nobody knows which row is there, or minus one when the row or its column is not found.</returns>
    internal int Find(TableRows rows)
    {
        if (!IsIn(rows))
        {
            return -1;
        }

        if (Key is not { } key)
        {
            return rows.HasKey ? -1 : Within(rows);
        }

        var row = rows.Find(key, _row);
        if (rows.Columns != rows.Table.Columns.Count)
        {
            // The number of a row that has no key of its own can belong to another row after the table was written again.
            return row >= 0 && HasSameValues(rows, row) ? row : -1;
        }

        return row >= 0 || rows.KeyAt(_row) is not null ? row : Within(rows);
    }

    /// <summary>Selects the same column in a row. The list keeps its position unless the row was in view and would not be any more.</summary>
    /// <param name="grid">Grid that shows the changed table.</param>
    /// <param name="rows">Rows of the changed table.</param>
    /// <param name="row">Position of the row that <see cref="Find"/> has found.</param>
    internal void Select(ResultGrid grid, TableRows rows, int row)
    {
        grid.Offset = Offset;
        grid.Select(row, rows.IndexOf(_column));
        if (!_isVisible)
        {
            grid.Offset = Offset;
        }
    }

    /// <summary>Reports whether the changed table still has the column, and the key by which the row is found. Text that is meant for a lost column must not reach another one.</summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <returns>Whether the cell can be looked for.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsIn(TableRows rows) => IsSelected && rows.IndexOf(_column) >= 0 && rows.HasSameKey(_rows);

    /// <summary>Gets the earlier position, if the changed table has as many rows.</summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <returns>The position, or minus one.</returns>
    private int Within(TableRows rows) => _row < rows.Pages.Count ? _row : -1;

    /// <summary>Compares the values of the columns that the table had before and still has.</summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <param name="row">Position of a row in memory.</param>
    /// <returns>Whether it is the same row.</returns>
    private bool HasSameValues(TableRows rows, int row)
    {
        if (_values is not { } values || rows.Pages.Loaded(row) is not { } present)
        {
            return false;
        }

        for (var column = 0; column < _rows.Columns; column++)
        {
            var other = rows.IndexOf(_rows.Table.Columns[column].Name);
            if (other >= 0 && !ValueComparer.Same(ValueComparer.At(values, column), ValueComparer.At(present, other)))
            {
                return false;
            }
        }

        return true;
    }
}
