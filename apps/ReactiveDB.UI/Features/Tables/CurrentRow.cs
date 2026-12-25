// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>
/// The row of a table that the user works with. The selection, the open cell and the form stay at it while other rows arrive, and a change reaches this row or none.
/// </summary>
internal sealed class CurrentRow
{
    /// <summary>Tells that the table was opened again.</summary>
    private const string OtherStructure = "The structure of this table changed, so nothing is selected.";

    /// <summary>Tells what to do about a changed row that others deleted.</summary>
    private const string Deleted = "Its row was deleted. Undo the change, or discard the changes.";

    /// <summary>Tells what to do about a changed row that is not found.</summary>
    private const string Moved = "Its row has another place now. Find the row to correct it, or discard the changes.";

    /// <summary>Tells how to reach a changed row while the user works in another one.</summary>
    private const string Marked = "Its row is marked. Save again to go to it.";

    /// <summary>Rows and their inputs.</summary>
    private readonly DataSection _section;

    /// <summary>Grid and form.</summary>
    private readonly TableLayout _view;

    /// <summary>Shows the mistake of the current cell.</summary>
    private readonly EditBar _edits;

    /// <summary>Shows a message.</summary>
    private readonly Action<string> _report;

    /// <summary>Recognizes the row.</summary>
    private readonly RowFollower _follower;

    /// <summary>Initializes a new instance of the <see cref="CurrentRow"/> class.</summary>
    /// <param name="section">Rows and their inputs.</param>
    /// <param name="view">Grid and form.</param>
    /// <param name="edits">Shows the mistake of the current cell.</param>
    /// <param name="commit">Writes the text that is being typed into its row.</param>
    /// <param name="report">Shows a message.</param>
    internal CurrentRow(DataSection section, TableLayout view, EditBar edits, Action commit, Action<string> report)
    {
        (_section, _view, _edits, _report) = (section, view, edits, report);
        _follower = new(Grid, MoveInputs, commit, report);
        Grid.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, true);
    }

    /// <summary>Gets a value indicating whether so many rows are selected that a refresh would reduce the selection.</summary>
    internal bool HasManyRows => _section.Rows is { HasKey: true } && _follower.HasManyRows;

    /// <summary>Gets a value indicating whether the keyboard is in the rows or in the form of one.</summary>
    internal bool HasKeyboard => FocusFinder.IsWithin(_view.Panel) || FocusFinder.IsWithin(_view.Form);

    /// <summary>Gets a value indicating whether the user chose the current row. Otherwise the first of the rows that are on their way takes its place.</summary>
    internal bool IsChosen => _follower.IsChosen;

    /// <summary>Gets the grid.</summary>
    private ResultGrid Grid => _view.Panel.Grid;

    /// <summary>Follows the row to its present place, and shows it in the form with its mistake.</summary>
    /// <param name="rows">Rows.</param>
    internal void Show(TableRows rows)
    {
        if (_follower.IsMoving)
        {
            return;
        }

        // The keyboard is in the list or calendar while one is open.
        var form = _view.Form;
        var isUsed = form.IsUsed;
        var isInForm = _view.ShowsForm && (isUsed || FocusFinder.IsWithin(form));
        _follower.Follow(rows, isUsed || _section.Editing is { IsOpen: true });
        ShowForm(rows);
        if (isInForm && Grid.Current is null && !FocusFinder.IsWithin(form))
        {
            // The fields that had the keyboard have no row any more.
            _section.Focus();
        }
    }

    /// <summary>Reads the rows of other conditions or of another order.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="query">Conditions and order.</param>
    /// <param name="keepsRow">Whether the user works with a row already, which stays the current one as long as it is shown. Otherwise, whichever row takes the first place becomes it.</param>
    internal void Replace(TableRows rows, TableQuery query, bool keepsRow)
    {
        if (keepsRow && Grid.Current is not null)
        {
            Show(rows);
            _follower.Choose();
            rows.Pages.Show(query);
            return;
        }

        rows.Pages.Show(query);
        Grid.GoTo(0);
        _follower.Restart(rows);
    }

    /// <summary>
    /// Selects the same row and column after the table was opened with another structure, and keeps the position of the list.
    /// When the row is not found, nothing is selected, because the user did not choose the first of the other rows.
    /// </summary>
    /// <param name="rows">Rows of the changed table.</param>
    /// <param name="place">Earlier cell, or null when there was none.</param>
    internal void Return(TableRows rows, CellPlace? place)
    {
        if (place is null)
        {
            return;
        }

        var row = place.Find(rows);
        if (row < 0)
        {
            Grid.Offset = place.Offset;
            Grid.Release();
            if (place.IsSelected)
            {
                _report(OtherStructure);
            }

            return;
        }

        place.Select(Grid, rows, row);
        if (place.Key is { } key)
        {
            _follower.Expect(rows, key);
        }

        if (place.HasSeveralRows)
        {
            _report(RowFollower.Reduced);
        }
    }

    /// <summary>
    /// Goes to a row with unsaved changes, wherever it is now. When its last place is not in memory, nothing can be changed there before the row was recognized.
    /// When the user has gone on to another row meanwhile, that one stays selected, because the next keys are meant for it.
    /// </summary>
    /// <param name="edit">Unsaved state of the row.</param>
    /// <param name="column">Column of the table, or -1 for the first one that can be edited.</param>
    /// <returns>Null when the row or its last place is selected, or else how the user reaches the row.</returns>
    internal string? GoTo(RowEdit edit, int column)
    {
        if (_section is not { Rows: { } rows, Actions: { } actions })
        {
            return Moved;
        }

        var row = rows.Find(edit);
        if (row < 0 && (edit.Index >= rows.Pages.Count || rows.KeyAt(edit.Index) is not null))
        {
            return rows.IsComplete ? Deleted : Moved;
        }

        if (actions.IsLate && HasKeyboard)
        {
            return Marked;
        }

        actions.Show(row < 0 ? edit.Index : row, column);
        _follower.Expect(rows, edit.Key);
        return null;
    }

    /// <summary>Says that a key needs a selected row, when nothing is selected although there are rows.</summary>
    /// <returns>Whether it was said.</returns>
    internal bool AsksForRow()
    {
        if (!Grid.IsReleased || _section.Rows is not { Rows.Count: > 0 })
        {
            return false;
        }

        _report(ResultGrid.NothingSelected);
        return true;
    }

    /// <summary>Makes sure that a change or a copy concerns the row that the user chose, also when other rows arrived a moment ago. Otherwise says why nothing is done.</summary>
    /// <param name="isChange">Whether the row is to be changed. A copy needs less certainty.</param>
    /// <returns>Whether it can go on. In an empty table, there is no row to miss.</returns>
    internal bool IsReady(bool isChange = true)
    {
        if (AsksForRow() || _section.Rows is not { } rows)
        {
            return false;
        }

        Show(rows);
        _follower.Choose();
        if (Grid.IsReleased)
        {
            return rows.Rows.Count == 0;
        }

        if (!_follower.IsAway(rows, isChange))
        {
            return true;
        }

        _ = rows.Rows.Row(Grid.Range.Row);
        _ = rows.Rows.Row(Grid.Range.AnchorRow);
        _report(EditBuffer.Loading);
        return false;
    }

    /// <summary>Edits the current cell.</summary>
    /// <param name="request">Cell and the first typed characters.</param>
    internal void Edit(GridEdit request)
    {
        if (IsReady() && Grid.Current is { } cell)
        {
            _section.Editing?.Open(request with { Row = cell.Row });
        }
    }

    /// <summary>Edits the current cell and opens the list, calendar or related table of its value.</summary>
    internal void OpenChoices()
    {
        if (IsReady() && Grid.Current is { } cell)
        {
            _section.Editing?.OpenChoices(cell.Row, cell.Column);
        }
    }

    /// <summary>Chooses the row of another table for a value in the form.</summary>
    /// <param name="column">Column of the table.</param>
    internal void LookUp(int column)
    {
        if (IsReady() && Grid.Current is { } cell)
        {
            _ = _section.Editing?.LookUpAsync(cell.Row, column);
        }
    }

    /// <summary>Goes to another row. While nothing is selected, goes to the row at the place of the last one.</summary>
    /// <param name="distance">Number of rows.</param>
    internal void Move(int distance)
    {
        if (Grid.Current is { } cell)
        {
            Grid.GoTo(cell.Row + distance);
        }
        else if (Grid.IsReleased)
        {
            Grid.GoTo(Grid.Range.Row);
        }
    }

    /// <summary>Shows the row in the form. The form shows the mistake of a value below it, and the grid shows it above the buttons for the changes.</summary>
    /// <param name="rows">Rows.</param>
    private void ShowForm(TableRows rows)
    {
        var cell = Grid.Current;
        _edits.ShowError(cell is { } current && !_view.ShowsForm ? rows.Edits?.Error(current.Row, current.Column) : null);
        if (_view.ShowsForm)
        {
            _view.Form.Show(rows, Grid.Columns.Order, cell?.Row ?? -1);
        }
    }

    /// <summary>Moves the inputs with the row.</summary>
    /// <param name="before">Earlier place of the row.</param>
    /// <param name="row">Present place of the row.</param>
    private void MoveInputs(int before, int row)
    {
        _section.Editing?.Follow(before, row);
        _view.Form.Follow(before, row);
    }

    /// <summary>Remembers that the user chose the row below the pointer. The grid does not tell it when the row was selected before.</summary>
    /// <param name="sender">Grid.</param>
    /// <param name="e">Pointer details.</param>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Grid.HasRowAt(e.GetPosition(Grid)))
        {
            _follower.Choose();
        }
    }
}
