// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Changes the selected rows and cells of a table that can be edited. Nothing is stored until the changes are saved.</summary>
/// <param name="shell">Application.</param>
/// <param name="rows">Rows with their unsaved changes.</param>
/// <param name="grid">Grid that shows them.</param>
/// <param name="focus">Moves the keyboard to a column of the current row.</param>
/// <param name="cancellationToken">Stops loading rows when the page closes.</param>
internal sealed class RowActions(AppShell shell, TableRows rows, ResultGrid grid, Action<int> focus, CancellationToken cancellationToken)
{
    /// <summary>Unsaved changes.</summary>
    private readonly EditBuffer _edits = rows.Edits ?? throw new InvalidOperationException(rows.Table.ReadOnlyReason);

    /// <summary>Stops the running change, or null.</summary>
    private CancellationTokenSource? _stopping;

    /// <summary>Number of steps before the running change.</summary>
    private int _steps;

    /// <summary>Gets a value indicating whether complete rows are selected.</summary>
    internal bool SelectsRows => grid.Current is not null && grid.Columns.Count > 1 && grid.Range is { Left: 0 } range && range.Right == grid.Columns.Count - 1;

    /// <summary>Gets a value indicating whether the user has continued with something else since the present work was asked for.</summary>
    internal bool IsLate => shell.Steps.IsLate;

    /// <summary>Gets the first selected row and the number of rows.</summary>
    private (int First, int Count) Selected => (grid.Range.Top, grid.Range.Bottom - grid.Range.Top + 1);

    /// <summary>Gets the token of the running change. An action reads it when it starts.</summary>
    private CancellationToken Token => _stopping?.Token ?? cancellationToken;

    /// <summary>Runs a change, and remembers it until it ends, so that saving waits for it. Only one runs at a time.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of the change.</returns>
    internal Task RunAsync(Func<RowActions, Task> change)
    {
        if (Refuses())
        {
            return Task.CompletedTask;
        }

        var running = ChangeAsync(change);
        rows.Changing = Task.WhenAny(running);
        return running;
    }

    /// <summary>Explains why the rows cannot be changed now.</summary>
    /// <returns>Whether they are being changed or saved.</returns>
    internal bool Refuses()
    {
        if (rows.Busy is not { } busy)
        {
            return false;
        }

        shell.Work.Report(busy);
        return true;
    }

    /// <summary>Takes the last edit back. A change that still reads its rows is the last one, and is given up.</summary>
    internal void Undo()
    {
        if (!rows.IsChanging)
        {
            _edits.Undo();
            return;
        }

        Stop();
        shell.Work.Report("Canceled the change.");
    }

    /// <summary>Repeats the edit that was taken back.</summary>
    internal void Redo()
    {
        if (!Refuses())
        {
            _edits.Redo();
        }
    }

    /// <summary>Gives the running change up. Nothing of it remains, and the rows can be changed at once.</summary>
    internal void Stop()
    {
        if (!rows.IsChanging)
        {
            return;
        }

        _ = _stopping?.CancelAsync();
        rows.Changing = Task.CompletedTask;
        if (_edits.Steps != _steps)
        {
            // The rows arrived just before.
            _edits.Undo();
        }
    }

    /// <summary>Adds an empty row and moves to its first value.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add() => _ = Append(_edits.Add);

    /// <summary>Starts the next row after the last value of a new one.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddNext() => _ = Append(_edits.Offer);

    /// <summary>Adds a copy of the current row.</summary>
    /// <returns>Completion of the change.</returns>
    internal Task DuplicateAsync()
    {
        if (grid.Current is not { } cell || !Append(() => _edits.Duplicate(cell.Row)))
        {
            shell.Work.Report("This row is still loading. Try again in a moment.");
            return Task.CompletedTask;
        }

        shell.Work.Report(NeedsKey() ? "Copied the row to the end. Give it a new key before you save." : "Copied the row to the end.");
        return Task.CompletedTask;
    }

    /// <summary>Marks the selected rows for removal.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task DeleteAsync()
    {
        var token = Token;
        var (first, count) = Selected;
        var deleted = await _edits.DeleteAsync(first, count, token);
        token.ThrowIfCancellationRequested();
        shell.Work.Report($"{StatusText.Rows(deleted)} will be deleted when you save.");
    }

    /// <summary>Discards the changes of the selected rows.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task RevertAsync()
    {
        var (first, count) = Selected;
        _ = await _edits.RevertAsync(first, count, Token);
    }

    /// <summary>Writes one value into the selected cells.</summary>
    /// <param name="value">Null or <see cref="DefaultValue"/>.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task SetAsync(object? value)
    {
        var (first, count) = Selected;
        var columns = grid.SelectedColumns;
        if (count == 1 && columns is [var column])
        {
            if (_edits.Set(first, column, value) is { } error)
            {
                shell.Work.Report(error);
            }

            return;
        }

        _ = await _edits.FillAsync(first, count, columns, value, Token);
    }

    /// <summary>Copies the first selected row into the others, or the row above into the only selected one.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task FillDownAsync()
    {
        var (first, count) = Selected;
        var start = count == 1 ? first - 1 : first;
        if (start < 0)
        {
            shell.Work.Report("Select the cells to fill, starting with the one that has the value.");
            return;
        }

        var token = Token;
        var filled = await _edits.FillDownAsync(start, first + count - start, grid.SelectedColumns, token);
        token.ThrowIfCancellationRequested();
        shell.Work.Report($"Filled {StatusText.Rows(filled - 1)}.");
    }

    /// <summary>Writes the clipboard into the cells from the current one. A single value fills the whole selection.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task PasteAsync()
    {
        // The program that has the text can answer late, and the user goes on meanwhile.
        var token = Token;
        var (first, count) = Selected;
        var start = (rows.Pages.Query, rows.Pages.Version, Row: first, Chosen: _edits.At(first));
        var (columns, following) = (grid.SelectedColumns, ColumnsFrom(grid.Range.Left));
        if (TopLevel.GetTopLevel(grid)?.Clipboard is not { } clipboard || await clipboard.TryGetTextAsync().WaitAsync(token) is not { Length: > 0 } text)
        {
            shell.Work.Report("The clipboard has no text.");
            return;
        }

        first = Find(start, count == 1 && !text.AsSpan().TrimEnd("\r\n").Contains('\n'));
        if (first < 0)
        {
            shell.Work.Report("Other rows are shown now. Select the cell and paste again.");
            return;
        }

        var isSingle = !text.AsSpan().TrimEnd("\r\n").ContainsAny('\t', '\n') && text[0] != '"';
        if (isSingle && (count > 1 || columns.Length > 1))
        {
            text = Repeat(text.TrimEnd('\r', '\n'), columns.Length, count);
        }
        else
        {
            columns = following;
        }

        var outcome = await _edits.PasteAsync(first, columns, text, token);
        token.ThrowIfCancellationRequested();
        grid.Update();
        shell.Work.Report(Describe(outcome));
    }

    /// <summary>Moves to a cell, also in a row that was added just now. The keyboard stays where it is when the user has gone on meanwhile.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the table, or -1 for the first one that can be edited.</param>
    internal void Show(int row, int column = -1)
    {
        grid.Update();
        grid.Select(row, column < 0 ? FirstEditable() : column);
        if (!IsLate)
        {
            focus(grid.Current?.Column ?? -1);
        }
    }

    /// <summary>Writes a value for every cell of a selection.</summary>
    /// <param name="value">Text of the value.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="lines">Number of rows.</param>
    /// <returns>Text in the form of a spreadsheet.</returns>
    /// <exception cref="InvalidOperationException">The selection has too many rows.</exception>
    private static string Repeat(string value, int columns, int lines)
    {
        if (lines > EditBuffer.MaximumRows)
        {
            throw new InvalidOperationException($"Fill at most {EditBuffer.MaximumRows:N0} rows in one step.");
        }

        var line = string.Join('\t', Enumerable.Repeat(value, columns));
        return string.Join('\n', Enumerable.Repeat(line, lines));
    }

    /// <summary>Describes what was pasted.</summary>
    /// <param name="outcome">Numbers of rows and values.</param>
    /// <returns>The message.</returns>
    private static string Describe(PasteOutcome outcome)
    {
        var added = outcome.Added == 0 ? string.Empty : $", {outcome.Added:N0} of them new";
        var invalid = outcome.Invalid == 0 ? string.Empty : $" {StatusText.Count(outcome.Invalid, "value")} must be corrected.";
        var skipped = outcome.Skipped == 0 ? string.Empty : $" {StatusText.Count(outcome.Skipped, "value")} did not fit.";
        return $"Pasted {StatusText.Rows(outcome.Rows)}{added}.{invalid}{skipped}";
    }

    /// <summary>Adds a row at the end and moves to its first value.</summary>
    /// <param name="add">Adds the row and returns its position, or minus one when it cannot be added.</param>
    /// <returns>Whether the row was added.</returns>
    private bool Append(Func<int> add)
    {
        // Pages that are being read must not move the end any more. The changes are announced too late for that.
        rows.Pages.Hold(true);
        var row = add();
        if (row < 0)
        {
            rows.Pages.Hold(_edits.Summary.Value.Added != 0);
            return false;
        }

        grid.Update();
        grid.Select(_edits.Count - 1, FirstEditable());
        focus(grid.Current?.Column ?? -1);
        return true;
    }

    /// <summary>Runs a change until it ends or is given up.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of the change.</returns>
    private async Task ChangeAsync(Func<RowActions, Task> change)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        (_stopping, _steps) = (stopping, _edits.Steps);
        var running = change(this);
        try
        {
            await running.WaitAsync(stopping.Token);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Whoever stopped the change says so, and its errors do not matter any more.
            _ = running.ContinueWith(static ended => ended.Exception, TaskScheduler.Default);
        }
        finally
        {
            _stopping = ReferenceEquals(_stopping, stopping) ? null : _stopping;
        }
    }

    /// <summary>Determines whether a row took the place of the one that was chosen. The order can be another one, or the rows were read again and somebody else had added or deleted some.</summary>
    /// <param name="query">Rows that were shown.</param>
    /// <param name="row">Row.</param>
    /// <param name="chosen">The chosen row, or null when it was not known.</param>
    /// <returns>True when another row is there. A row that is still loading can be the same one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsAnother(TableQuery query, int row, EditRow? chosen) => !ReferenceEquals(query, rows.Pages.Query) || (chosen is not null && _edits.At(row) is { } now && !now.IsSame(chosen));

    /// <summary>Finds the row that was the first selected one before the user or another program was busy with something else.</summary>
    /// <param name="start">Rows and the selected one at that time.</param>
    /// <param name="isAlone">Whether only this row is concerned. The rows below it are only known as long as all of them stay.</param>
    /// <returns>Its place, or minus one when other rows are shown now.</returns>
    private int Find((TableQuery Query, int Version, int Row, EditRow? Chosen) start, bool isAlone)
    {
        if (!isAlone && start.Version != rows.Pages.Version)
        {
            return -1;
        }

        var row = start.Chosen is { Values: null } added ? _edits.Find(added.Key, start.Row) : start.Row;
        return row < 0 || IsAnother(start.Query, row, start.Chosen) ? -1 : row;
    }

    /// <summary>Finds the first visible column that a person fills in.</summary>
    /// <returns>Column of the table.</returns>
    private int FirstEditable()
    {
        for (var position = 0; position < grid.Columns.Count; position++)
        {
            var column = grid.Columns.Model(position);
            if (!IsAutomatic(rows.Table.Columns[column]))
            {
                return column;
            }
        }

        return grid.Columns.Model(0);
    }

    /// <summary>Checks whether the source finds the value of a new row, such as the next number of a sequence.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether nobody has to fill it in.</returns>
    private bool IsAutomatic(ColumnModel column) => column is { IsIdentity: true } or { IsWritten: true }
        || (column.Default is not null && IsKey(column.Name));

    /// <summary>Checks whether a person has to choose the key of a new row.</summary>
    /// <returns>Whether the source does not find it.</returns>
    private bool NeedsKey()
    {
        foreach (var column in rows.Table.Columns)
        {
            if (IsKey(column.Name) && !IsAutomatic(column))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether a column helps to identify a row.</summary>
    /// <param name="name">Exact name of the column.</param>
    /// <returns>Whether it belongs to the key.</returns>
    private bool IsKey(string name)
    {
        foreach (var part in rows.Table.RowKey)
        {
            if (part == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists the visible columns from a position to the end.</summary>
    /// <param name="position">First position.</param>
    /// <returns>Columns of the table.</returns>
    private int[] ColumnsFrom(int position)
    {
        var columns = new int[grid.Columns.Count - position];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = grid.Columns.Model(position + index);
        }

        return columns;
    }
}
