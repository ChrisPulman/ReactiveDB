// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Edits values where they are shown, with an input that suits their type. Enter and Tab store the value and move on, and Escape keeps the old one.</summary>
/// <param name="shell">Application.</param>
/// <param name="rows">Rows with their unsaved changes.</param>
/// <param name="actions">Adds rows.</param>
/// <param name="grid">Grid that shows them.</param>
internal sealed class CellEditing(AppShell shell, TableRows rows, RowActions actions, ResultGrid grid)
{
    /// <summary>Longest text that is edited in a cell. Longer text opens a larger window.</summary>
    private const int CellLength = 1000;

    /// <summary>Unsaved changes.</summary>
    private readonly EditBuffer _edits = rows.Edits!;

    /// <summary>Input over the cell, or null.</summary>
    private ValueInput? _input;

    /// <summary>Row of the input.</summary>
    private int _row;

    /// <summary>Row that receives the text, wherever a refresh moves it.</summary>
    private EditRow? _place;

    /// <summary>Column of the input.</summary>
    private int _column;

    /// <summary>Whether typing started the input, so that the arrow keys store the value and move on.</summary>
    private bool _isTyping;

    /// <summary>Number of windows for values that are open or about to open.</summary>
    private int _asking;

    /// <summary>Gets a value indicating whether a cell is being edited.</summary>
    internal bool IsOpen => _input is not null && ReferenceEquals(grid.Editor, _input);

    /// <summary>Gets a value indicating whether a window for a value is open or about to open. Its outcome is written into these rows.</summary>
    internal bool IsAsking => _asking != 0;

    /// <summary>Edits a cell.</summary>
    /// <param name="request">Cell and the first typed characters.</param>
    internal void Open(GridEdit request)
    {
        Commit();
        if (Refusal(request.Row, request.Column) is { } refusal)
        {
            shell.Work.Report(refusal);
            return;
        }

        var format = rows.Format(request.Column);
        var text = _edits.Text(request.Row, request.Column);
        if (request.Text is " " && format.Kind is ValueKind.Boolean)
        {
            _ = _edits.Type(request.Row, request.Column, bool.TryParse(text, out var isOn) && isOn ? "false" : "true");
            return;
        }

        if (request.Text is null && (format.Kind is ValueKind.Binary || text.Length > CellLength || text.AsSpan().ContainsAny('\n', '\r')))
        {
            _ = ExpandAsync(request.Row, request.Column);
            return;
        }

        ShowInput(request, text);
    }

    /// <summary>Edits a cell and opens the list, calendar or related table of its value.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    internal void OpenChoices(int row, int column)
    {
        Open(new(row, column, null));
        if (IsOpen && _input is { IsOpen: false } input)
        {
            _ = input.Open();
        }
    }

    /// <summary>Moves past a cell of a changed row, so that a row can be filled in with Tab although some cells keep their value.</summary>
    /// <param name="step">One for the next cell, minus one for the one before.</param>
    /// <returns>Whether the row has unsaved changes and another cell in this direction. Otherwise Tab leaves the rows.</returns>
    internal bool Skip(int step)
    {
        if (grid.Current is not { } cell || _edits.Edit(cell.Row) is null)
        {
            return false;
        }

        var position = grid.Columns.PositionOf(cell.Column) + step;
        if (position < 0 || position >= grid.Columns.Count)
        {
            return false;
        }

        grid.Select(cell.Row, grid.Columns.Model(position));
        return true;
    }

    /// <summary>Moves the input with its row, which has another place now.</summary>
    /// <param name="before">Earlier place of the row.</param>
    /// <param name="row">Present place of the row.</param>
    internal void Follow(int before, int row)
    {
        if (_row != before)
        {
            return;
        }

        _row = row;
        if (IsOpen)
        {
            grid.MoveEditor(row);
        }
    }

    /// <summary>Stores the present input, if there is one.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Commit() => Close(true);

    /// <summary>Opens a value in a larger window.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>Completion of the dialog.</returns>
    internal async Task ExpandAsync(int row, int column)
    {
        var typed = IsOpen && _row == row && _column == column ? _input!.Text : null;
        if (rows.Rows.Row(row) is not { } values || (typed is null ? _edits.At(row) : _place) is not { } target)
        {
            // A text that is being typed stays in its cell.
            shell.Work.Report(EditBuffer.Loading);
            return;
        }

        Close(typed is null);
        var refusal = Refusal(row, column);
        var value = typed is null ? values[column] : typed;
        var place = new ValuePlace(rows.Table.Columns[column].Name, rows.Format(column), refusal);
        _asking++;
        try
        {
            await ValueDialog.ShowAsync(
                shell,
                place,
                value,
                typed ?? _edits.Text(row, column),
                changed => _ = changed is string text ? _edits.Type(target, column, text) : _edits.Set(target, column, changed));
        }
        finally
        {
            _asking--;
        }

        ReturnKeyboard();
    }

    /// <summary>Chooses the row of another table to which a value refers.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>Completion of the dialog.</returns>
    internal async Task LookUpAsync(int row, int column)
    {
        if (RelatedRows.KeyOf(rows.Table, rows.Table.Columns[column].Name) is not { } key)
        {
            return;
        }

        var typed = IsOpen ? _input!.Text : string.Empty;
        var target = IsOpen ? _place : _edits.At(row);
        var asked = _input;
        _asking++;
        try
        {
            if (Refusal(row, column) is { } refusal)
            {
                shell.Work.Report(refusal);
            }
            else if (await LookupDialog.ShowAsync(shell, rows.Session, key, typed == _edits.Text(row, column) ? string.Empty : typed) is { } chosen)
            {
                // The user can have gone on to another cell while the list was being read.
                Close(!ReferenceEquals(_input, asked));
                await rows.Changing;
                Choose(target, key, chosen);
            }
        }
        finally
        {
            _asking--;
        }

        ReturnKeyboard();
    }

    /// <summary>Returns the keyboard to the cell after a dialog. It stays in a field of the form, in the conditions or wherever else the user works.</summary>
    private void ReturnKeyboard()
    {
        if (FocusFinder.Current(grid) is null || FocusFinder.IsWithin(grid))
        {
            _ = IsOpen ? _input!.Editor.Focus() : grid.Focus();
        }
    }

    /// <summary>Writes the chosen row of another table.</summary>
    /// <param name="target">Row that refers to it.</param>
    /// <param name="key">Foreign key.</param>
    /// <param name="chosen">Values for the columns of the key.</param>
    private void Choose(EditRow? target, ForeignKeyModel key, IReadOnlyList<object?> chosen)
    {
        var problem = rows.Busy;
        for (var index = 0; index < chosen.Count && problem is null; index++)
        {
            problem = _edits.Set(target, rows.IndexOf(key.Columns[index]), chosen[index]);
        }

        if (problem is not null)
        {
            shell.Work.Report(problem);
        }
    }

    /// <summary>Explains why a cell cannot be edited now.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>The reason, or null.</returns>
    private string? Refusal(int row, int column)
    {
        if (rows.Busy is { } busy)
        {
            return busy;
        }

        if (_edits.Refusal(column) is { } refusal)
        {
            return refusal;
        }

        if (rows.Format(column).Kind is ValueKind.Fixed)
        {
            return $"Values of the type {rows.Table.Columns[column].Type} cannot be typed.";
        }

        if (rows.Rows.Loaded(row) is null)
        {
            return EditBuffer.Loading;
        }

        return _edits.Edit(row) is { IsDeleted: true } ? "This row will be deleted. Undo the deletion to change it." : null;
    }

    /// <summary>Places the input over the cell.</summary>
    /// <param name="request">Cell and the first typed characters.</param>
    /// <param name="text">Present text.</param>
    private void ShowInput(GridEdit request, string text)
    {
        var (row, column) = (request.Row, request.Column);
        var input = ValueInput.Create(ValueField.For(rows, column, () => _ = LookUpAsync(_row, column), () => _ = ExpandAsync(_row, column)) with { IsCompact = true, IsMultiLine = false });
        var isList = input.Editor is ComboBox;
        (_input, _row, _place, _column, _isTyping) = (input, row, _edits.At(row), column, request.Text is not null && !isList);
        input.Text = isList ? text : request.Text ?? text;
        input.SetPlaceholder(rows.Rows.Loaded(row)?[column] is DefaultValue ? "default" : "null");
        input.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        input.AddHandler(InputElement.LostFocusEvent, OnLeft, RoutingStrategies.Bubble);
        grid.ShowEditor(input, row, column);
        _ = input.Editor.Focus();
        input.Select(request.Text is null);
        if (input.Editor is not ComboBox list)
        {
            return;
        }

        input.Suggest(request.Text ?? text);
        _ = input.Open();
        list.DropDownClosed += (_, _) => Dispatcher.UIThread.Post(CommitChoice, input, DispatcherPriority.Input);
    }

    /// <summary>Stores a chosen value when its list closes.</summary>
    /// <param name="input">Input of the list.</param>
    private void CommitChoice(object? input)
    {
        if (ReferenceEquals(_input, input))
        {
            Commit();
        }
    }

    /// <summary>Stores or cancels the value and moves on.</summary>
    /// <param name="sender">Input.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_input is not { } input)
        {
            return;
        }

        if (input.IsOpen)
        {
            e.Handled = ChooseByTab(input, e);
            return;
        }

        if (ValueInput.IsOpening(e))
        {
            e.Handled = input.Open();
            return;
        }

        var step = (e.KeyModifiers & KeyModifiers.Shift) == 0 ? 1 : -1;
        switch (e.Key)
        {
            case Key.Enter:
            {
                Move(step, 0);
                break;
            }

            case Key.Tab:
            {
                Move(0, step);
                break;
            }

            case Key.Escape:
            {
                Close(false);
                break;
            }

            case Key.Up when _isTyping:
            {
                Move(-1, 0);
                break;
            }

            case Key.Down when _isTyping:
            {
                Move(1, 0);
                break;
            }

            case Key.F2 when step < 0:
            {
                _ = ExpandAsync(_row, _column);
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Takes the marked entry of an open list and moves on, so that a row can be filled in with Tab alone.</summary>
    /// <param name="input">Input with an open list or calendar.</param>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key was used.</returns>
    private bool ChooseByTab(ValueInput input, KeyEventArgs e)
    {
        if (e.Key is not Key.Tab || !input.TakeMarked())
        {
            return false;
        }

        Move(0, (e.KeyModifiers & KeyModifiers.Shift) == 0 ? 1 : -1);
        return true;
    }

    /// <summary>Stores the value when the keyboard leaves the input for something other than its list, calendar or dialog.</summary>
    /// <param name="sender">Input.</param>
    /// <param name="e">Focus details.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnLeft(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(CommitLeft, DispatcherPriority.Input);

    /// <summary>Stores the value unless the keyboard is still in the input or in something that belongs to it.</summary>
    private void CommitLeft()
    {
        if (!IsAsking && _input is { IsOpen: false, IsKeyboardFocusWithin: false })
        {
            Commit();
        }
    }

    /// <summary>Stores the value and moves the current cell.</summary>
    /// <param name="down">Rows to move.</param>
    /// <param name="right">Columns to move. The next row starts after the last one.</param>
    private void Move(int down, int right)
    {
        var column = _column;
        Commit();
        if (grid.IsReleased)
        {
            // The row was deleted meanwhile. The one beside it was not chosen by the user.
            return;
        }

        // Storing the value can have shown that the row has another place now.
        var row = _row;
        var columns = grid.Columns;
        var position = columns.PositionOf(column) + right;
        if (position >= columns.Count)
        {
            position = 0;
            down = 1;
        }
        else if (position < 0)
        {
            position = row == 0 ? 0 : columns.Count - 1;
            down = -1;
        }

        // Tab after the last value of a new row starts the next one, so that rows can be typed one after another.
        if (right > 0 && down > 0 && row == _edits.Count - 1 && _edits.Edit(row) is { Original: null })
        {
            actions.AddNext();
            return;
        }

        grid.Select(Math.Clamp(row + down, 0, Math.Max(0, _edits.Count - 1)), columns.Model(position));
    }

    /// <summary>Removes the input.</summary>
    /// <param name="stores">Whether its text becomes the value.</param>
    private void Close(bool stores)
    {
        if (_input is not { } input)
        {
            return;
        }

        var isShown = IsOpen;
        _input = null;

        // A choice in a list or calendar that stays open would be lost.
        input.Close();
        var text = input.Text;
        if (isShown)
        {
            grid.CloseEditor();
        }

        // A list without a selection keeps the missing value.
        if (stores && (input.Editor is TextBox || text.Length != 0))
        {
            _ = _edits.Type(_place, _column, text);
        }
    }
}
