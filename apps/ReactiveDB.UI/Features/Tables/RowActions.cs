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

    /// <summary>Gets the completion of the latest change, which has to read the rows that are not in memory. It never fails.</summary>
    internal Task Changing { get; private set; } = Task.CompletedTask;

    /// <summary>Gets a value indicating whether the latest change is still reading its rows.</summary>
    internal bool IsChanging => !Changing.IsCompleted;

    /// <summary>Gets a value indicating whether complete rows are selected.</summary>
    internal bool SelectsRows => grid.Current is not null && grid.Columns.Count > 1 && grid.Range is { Left: 0 } range && range.Right == grid.Columns.Count - 1;

    /// <summary>Gets the first selected row and the number of rows.</summary>
    private (int First, int Count) Selected => (grid.Range.Top, grid.Range.Bottom - grid.Range.Top + 1);

    /// <summary>Runs a change, and remembers it until it ends, so that saving waits for it.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of the change.</returns>
    internal Task RunAsync(Func<RowActions, Task> change)
    {
        var running = change(this);
        Changing = Task.WhenAny(running);
        return running;
    }

    /// <summary>Adds an empty row and moves to its first value.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add() => Show(_edits.Add());

    /// <summary>Starts the next row after the last value of a new one.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddNext() => Show(_edits.Offer());

    /// <summary>Adds a copy of the current row.</summary>
    /// <returns>Completion of the change.</returns>
    internal Task DuplicateAsync()
    {
        var index = grid.Current is { } cell ? _edits.Duplicate(cell.Row) : -1;
        if (index < 0)
        {
            shell.Work.Report("This row is still loading. Try again in a moment.");
            return Task.CompletedTask;
        }

        Show(index);
        shell.Work.Report(NeedsKey() ? "Copied the row to the end. Give it a new key before you save." : "Copied the row to the end.");
        return Task.CompletedTask;
    }

    /// <summary>Marks the selected rows for removal.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task DeleteAsync()
    {
        var (first, count) = Selected;
        var deleted = await _edits.DeleteAsync(first, count, cancellationToken);
        shell.Work.Report($"{StatusText.Rows(deleted)} will be deleted when you save.");
    }

    /// <summary>Discards the changes of the selected rows.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task RevertAsync()
    {
        var (first, count) = Selected;
        _ = await _edits.RevertAsync(first, count, cancellationToken);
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

        _ = await _edits.FillAsync(first, count, columns, value, cancellationToken);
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

        var filled = await _edits.FillDownAsync(start, first + count - start, grid.SelectedColumns, cancellationToken);
        shell.Work.Report($"Filled {StatusText.Rows(filled - 1)}.");
    }

    /// <summary>Writes the clipboard into the cells from the current one. A single value fills the whole selection.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(grid)?.Clipboard is not { } clipboard || await clipboard.TryGetTextAsync() is not { Length: > 0 } text)
        {
            shell.Work.Report("The clipboard has no text.");
            return;
        }

        var (first, count) = Selected;
        var columns = grid.SelectedColumns;
        var isSingle = !text.AsSpan().TrimEnd("\r\n").ContainsAny('\t', '\n') && text[0] != '"';
        if (isSingle && (count > 1 || columns.Length > 1))
        {
            text = Repeat(text.TrimEnd('\r', '\n'), columns.Length, count);
        }
        else
        {
            columns = ColumnsFrom(grid.Range.Left);
        }

        var outcome = await _edits.PasteAsync(grid.Current is null ? 0 : first, columns, text, cancellationToken);
        grid.Update();
        shell.Work.Report(Describe(outcome));
    }

    /// <summary>Moves to a cell, also in a row that was added just now.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the table, or -1 for the first one that can be edited.</param>
    internal void Show(int row, int column = -1)
    {
        grid.Update();
        grid.Select(row, column < 0 ? FirstEditable() : column);
        focus(grid.Current?.Column ?? -1);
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
    private bool IsAutomatic(ColumnModel column) => column is { IsIdentity: true } or { Computed: not null }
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
