// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Unsaved changes shown over the rows of a table. New rows follow the stored ones, and deleted rows stay visible until they are saved.
/// Changed rows are found by their key, so changes stay in place when the rows are read again.
/// </summary>
internal sealed class EditBuffer : IRowSource, IDisposable
{
    /// <summary>Largest number of rows in one step.</summary>
    internal const int MaximumRows = 10_000;

    /// <summary>Message for a row that has not arrived.</summary>
    internal const string Loading = "This row is still loading. Try again in a moment.";

    /// <summary>Message for a change of a new row that was taken back or saved meanwhile.</summary>
    private const string Gone = "The new row does not exist any more, so the value was not changed.";

    /// <summary>Guards the history.</summary>
    private readonly Lock _gate = new();

    /// <summary>Keeps announcements in order and ends them before the signals close. Handlers must not wait for another thread.</summary>
    private readonly Lock _announcing = new();

    /// <summary>Stored rows.</summary>
    private readonly IRowSource _rows;

    /// <summary>Column rules.</summary>
    private readonly EditColumns _columns;

    /// <summary>Announces changed rows.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>States that can be restored.</summary>
    private readonly EditHistory _history = new();

    /// <summary>Forwards announcements of the stored rows.</summary>
    private readonly IDisposable? _subscription;

    /// <summary>Rows of the latest list of changes, in its order.</summary>
    private RowEdit[] _submitted = [];

    /// <summary>State being shown.</summary>
    private EditState _state = EditState.Empty;

    /// <summary>Number of stored rows that was announced last.</summary>
    private int _count;

    /// <summary>Whether the buffer is closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="EditBuffer"/> class.</summary>
    /// <param name="table">Table prepared by <see cref="IRowEditor.Prepare"/>, with the columns of the rows.</param>
    /// <param name="rows">Stored rows, which the buffer does not close.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <exception cref="InvalidOperationException">The table cannot be edited.</exception>
    internal EditBuffer(TableModel table, IRowSource rows, ProviderDialect? provider)
    {
        _columns = new(table, provider);
        _rows = rows;
        _count = rows.Count;
        _subscription = rows.Changed?.Subscribe(Forward);
    }

    /// <inheritdoc/>
    public ColumnNames Columns => _rows.Columns;

    /// <inheritdoc/>
    public int Count => _rows.Count + State.Added.Count;

    /// <inheritdoc/>
    public bool IsLocal => _rows.IsLocal;

    /// <inheritdoc/>
    public bool HasMore => _rows.HasMore;

    /// <inheritdoc/>
    public IObservable<int>? Changed => _changed;

    /// <summary>Gets the numbers of unsaved rows.</summary>
    internal StateSignal<EditSummary> Summary { get; } = new(default);

    /// <summary>Gets whether anything is not saved.</summary>
    internal StateSignal<bool> HasChanges { get; } = new(false);

    /// <summary>Gets the table being edited.</summary>
    internal TableModel Table => _columns.Table;

    /// <summary>Gets a value indicating whether a step can be undone.</summary>
    internal bool CanUndo
    {
        get
        {
            lock (_gate)
            {
                return _history.CanUndo;
            }
        }
    }

    /// <summary>Gets the number of steps that were made, whether they were undone or not.</summary>
    internal int Steps
    {
        get
        {
            lock (_gate)
            {
                return _history.Steps;
            }
        }
    }

    /// <summary>Gets a value indicating whether an undone step can be repeated.</summary>
    internal bool CanRedo
    {
        get
        {
            lock (_gate)
            {
                return _history.CanRedo;
            }
        }
    }

    /// <summary>Gets the state being shown.</summary>
    private EditState State => Volatile.Read(ref _state);

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscription?.Dispose();
        lock (_announcing)
        {
            if (_isClosed)
            {
                return;
            }

            _isClosed = true;
            _changed.Dispose();
            Summary.Dispose();
            HasChanges.Dispose();
        }
    }

    /// <inheritdoc/>
    public object?[]? Row(int index) => index < _rows.Count ? Overlay(_rows.Row(index)) : Added(index)?.Current;

    /// <inheritdoc/>
    public object?[]? Loaded(int index) => index < _rows.Count ? Overlay(_rows.Loaded(index)) : Added(index)?.Current;

    /// <inheritdoc/>
    public async IAsyncEnumerable<object?[]> ScanAsync(int from, int to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var stored = Math.Min(to, _rows.Count);
        await foreach (var row in _rows.ScanAsync(from, Math.Max(from, stored), cancellationToken).ConfigureAwait(false))
        {
            yield return Overlay(row)!;
        }

        for (var index = Math.Max(from, stored); index < to && Added(index) is { } added; index++)
        {
            yield return added.Current;
        }
    }

    /// <summary>Gets the unsaved state of a row for drawing.</summary>
    /// <param name="index">Row.</param>
    /// <returns>The state, or null when the row is stored as it is shown.</returns>
    internal RowEdit? Edit(int index)
    {
        var state = State;
        if (index >= _rows.Count)
        {
            return Added(index);
        }

        return !state.Stored.IsEmpty && _rows.Loaded(index) is { } row ? state.Stored.GetValueOrDefault(_columns.KeyOf(row)) : null;
    }

    /// <summary>Gets the unsaved state of a stored row, wherever it is.</summary>
    /// <param name="key">Key of the row.</param>
    /// <returns>The state, or null when the row has no unsaved change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal RowEdit? Edit(RowKey key) => State.Stored.GetValueOrDefault(key);

    /// <summary>Gets the identity of a new row.</summary>
    /// <param name="index">Row.</param>
    /// <returns>The identity, or null when there is no new row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal RowKey? KeyAt(int index) => Added(index)?.Key;

    /// <summary>Finds a new row, whose place changes with the number of stored rows and with the new ones above it.</summary>
    /// <param name="key">Identity of the row.</param>
    /// <param name="expected">Where it probably is.</param>
    /// <returns>Its position, or minus one when it does not exist any more.</returns>
    internal int Find(RowKey key, int expected)
    {
        var end = _rows.Count;
        var position = PositionOf(State, key, expected - end);
        return position < 0 ? -1 : end + position;
    }

    /// <summary>Explains what is wrong with a cell.</summary>
    /// <param name="index">Row.</param>
    /// <param name="column">Column position.</param>
    /// <returns>The message, or null when nothing is known to be wrong.</returns>
    internal string? Error(int index, int column)
    {
        if (Edit(index) is not { IsDeleted: false } edit)
        {
            return null;
        }

        if (edit.Current[column] is RejectedText rejected)
        {
            return rejected.Error;
        }

        // The source does not always name the column, and then every changed cell shows the message.
        return edit.Refusal is { } refusal && (refusal.Column is null ? edit.Changes(column) : refusal.Column == Table.Columns[column].Name) ? refusal.Message : null;
    }

    /// <summary>Chooses a row, so that a change reaches it also after the rows were read again and moved.</summary>
    /// <param name="index">Row.</param>
    /// <returns>The row, or null while it is loading.</returns>
    internal EditRow? At(int index)
    {
        var end = _rows.Count;
        if (index >= end)
        {
            return Added(index) is { } added ? new(index, added.Key, null, index - end) : null;
        }

        return _rows.Row(index) is { } row ? new(index, _columns.KeyOf(row), row, -1) : null;
    }

    /// <summary>Gets the text to edit in a cell.</summary>
    /// <param name="index">Row.</param>
    /// <param name="column">Column position.</param>
    /// <returns>The text, which is empty for a missing value, a default and a row that is loading.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Text(int index, int column) => Text(At(index), column);

    /// <summary>Explains why the values of a column cannot be changed.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>The reason, or null when they can.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? Refusal(int column) => _columns.Refusal(column);

    /// <summary>Lists the values that a column accepts.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Texts to choose from, or an empty list when any value is possible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlyList<string> Choices(int column) => _columns.Choices(column);

    /// <summary>Writes typed text into a cell. Text that is not a value stays in the cell and is marked.</summary>
    /// <param name="index">Row.</param>
    /// <param name="column">Column position.</param>
    /// <param name="text">Typed text.</param>
    /// <returns>What to correct, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? Type(int index, int column, string text) => Type(At(index), column, text);

    /// <summary>Writes typed text into a cell. Text that is not a value stays in the cell and is marked.</summary>
    /// <param name="row">Row from <see cref="At"/>.</param>
    /// <param name="column">Column position.</param>
    /// <param name="text">Typed text.</param>
    /// <returns>What to correct, or null.</returns>
    internal string? Type(EditRow? row, int column, string text) => row is not null && Text(row, column) == text
        ? null
        : Change(row, column, edit => _columns.Type(edit, column, text));

    /// <summary>Writes a value into a cell.</summary>
    /// <param name="index">Row.</param>
    /// <param name="column">Column position.</param>
    /// <param name="value">Typed value, null, or <see cref="DefaultValue"/>.</param>
    /// <returns>What to correct, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? Set(int index, int column, object? value) => Set(At(index), column, value);

    /// <summary>Writes a value into a cell.</summary>
    /// <param name="row">Row from <see cref="At"/>.</param>
    /// <param name="column">Column position.</param>
    /// <param name="value">Typed value, null, or <see cref="DefaultValue"/>.</param>
    /// <returns>What to correct, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? Set(EditRow? row, int column, object? value) => Change(row, column, edit => _columns.Assign(edit, column, value));

    /// <summary>Adds an empty row at the end.</summary>
    /// <returns>Its position.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Add() => Append(_columns.Create(Count));

    /// <summary>Adds an empty row for the next values. It is not saved unless it gets one.</summary>
    /// <returns>Its position.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Offer() => Append(_columns.Create(Count) with { IsOffered = true });

    /// <summary>Adds a copy of a row at the end. Its key stays empty.</summary>
    /// <param name="index">Row to copy.</param>
    /// <returns>The position of the copy, or minus one while the row is loading.</returns>
    internal int Duplicate(int index) => Row(index) is { } row ? Append(_columns.Copy(Count, row)) : -1;

    /// <summary>Marks stored rows for removal and takes new rows away.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>The number of rows.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<int> DeleteAsync(int first, int count, CancellationToken cancellationToken) =>
        WriteAsync(first, count, false, static (edit, _) => edit.Original is null ? null : edit with { IsDeleted = true }, cancellationToken);

    /// <summary>Discards the changes of rows.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>The number of rows.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<int> RevertAsync(int first, int count, CancellationToken cancellationToken) => WriteAsync(first, count, false, static (_, _) => null, cancellationToken);

    /// <summary>Writes one value into many cells.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="columns">Column positions. Columns that cannot be changed are left out.</param>
    /// <param name="value">Typed value, null, or <see cref="DefaultValue"/>.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>The number of rows.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<int> FillAsync(int first, int count, IReadOnlyList<int> columns, object? value, CancellationToken cancellationToken) => WriteAsync(
        first,
        count,
        false,
        (edit, _) =>
        {
            foreach (var column in columns)
            {
                edit = _columns.Refusal(column) is null && !edit.IsDeleted ? _columns.Assign(edit, column, value) : edit;
            }

            return edit;
        },
        cancellationToken);

    /// <summary>Copies values of a row into the rows below it.</summary>
    /// <param name="first">Row to copy, followed by the rows that receive the values.</param>
    /// <param name="count">Number of rows including the first.</param>
    /// <param name="columns">Column positions. Columns that cannot be changed are left out.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>The number of rows including the first.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    internal ValueTask<int> FillDownAsync(int first, int count, IReadOnlyList<int> columns, CancellationToken cancellationToken)
    {
        object?[]? source = null;
        return WriteAsync(first, count, false, Copy, cancellationToken);

        RowEdit Copy(RowEdit edit, int index)
        {
            source ??= edit.Current;
            foreach (var column in columns)
            {
                edit = index != 0 && _columns.Refusal(column) is null && !edit.IsDeleted ? edit.With(column, source[column]) : edit;
            }

            return edit;
        }
    }

    /// <summary>Writes a tab-separated block into rows from a position. Rows after the last one are added.</summary>
    /// <param name="first">Row of the first line.</param>
    /// <param name="columns">Positions of the columns that receive the cells, in the order in which they are shown.</param>
    /// <param name="text">Copied text.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>What happened to the values.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    internal async ValueTask<PasteOutcome> PasteAsync(int first, IReadOnlyList<int> columns, string text, CancellationToken cancellationToken)
    {
        var lines = TabText.Parse(text, MaximumRows);
        var before = State.Added.Count;
        var invalid = 0;
        var used = 0;
        var cells = 0;
        lines.ForEach(line => cells += line.Length);
        var rows = await WriteAsync(first, lines.Count, true, PasteLine, cancellationToken).ConfigureAwait(false);
        return new(rows, State.Added.Count - before, invalid, cells - used);

        RowEdit PasteLine(RowEdit edit, int index)
        {
            var line = lines[index];
            for (var cell = 0; cell < Math.Min(line.Length, columns.Count); cell++)
            {
                if (_columns.Refusal(columns[cell]) is not null || edit.IsDeleted)
                {
                    continue;
                }

                edit = _columns.Paste(edit, columns[cell], line[cell]);
                invalid += edit.Current[columns[cell]] is RejectedText ? 1 : 0;
                used++;
            }

            return edit;
        }
    }

    /// <summary>Returns to the state before the last step.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Undo() => Move(static history => history.Undo());

    /// <summary>Repeats the last undone step.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Redo() => Move(static history => history.Redo());

    /// <summary>Forgets every change, for example after they were saved.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Clear() => Move(static history =>
    {
        history.Clear();
        return true;
    });

    /// <summary>Finds the first value that cannot be saved.</summary>
    /// <returns>Its row, column and message, or null when everything can be saved.</returns>
    internal (int Row, int Column, string Message)? Problem() =>
        FindProblem() is { } problem ? (Position(problem.Edit), problem.Column, problem.Message) : null;

    /// <summary>Finds the first value that cannot be saved and shows the reason in its cell. A new row has no messages before, because its values are entered one after the other.</summary>
    /// <returns>The row and its column, or null when everything can be saved.</returns>
    internal (RowEdit Edit, int Column)? ExplainProblem()
    {
        RowEdit edit;
        int column;
        lock (_gate)
        {
            if (FindProblem() is not { } problem)
            {
                return null;
            }

            column = problem.Column;
            edit = Mark(problem.Edit, Table.Columns[column].Name, problem.Message);
        }

        Announce(IRowSource.Everything);
        return (edit, column);
    }

    /// <summary>Lists the changes for an editor.</summary>
    /// <returns>Changes, whose positions belong to <see cref="Reject"/> and <see cref="Resolve"/> until the next call.</returns>
    /// <exception cref="InvalidOperationException">A value cannot be saved.</exception>
    internal IReadOnlyList<RowChange> Changes()
    {
        if (Problem() is { } problem)
        {
            throw new InvalidOperationException($"Row {problem.Row + 1:N0} cannot be saved. {problem.Message}");
        }

        lock (_gate)
        {
            _submitted = State.Edits();
            return Array.ConvertAll(_submitted, edit => edit.ToChange(Table));
        }
    }

    /// <summary>Marks the change that an editor refused.</summary>
    /// <param name="error">Refusal.</param>
    /// <returns>The row, or null when the source did not name it.</returns>
    internal RowEdit? Reject(RowChangeException error)
    {
        RowEdit marked;
        lock (_gate)
        {
            if (error.Index < 0 || error.Index >= _submitted.Length)
            {
                return null;
            }

            marked = Mark(_submitted[error.Index], error.Column, error.Message);
            _submitted[error.Index] = marked;
        }

        Announce(IRowSource.Everything);
        return marked;
    }

    /// <summary>Decides what happens to a change whose row is different in the source.</summary>
    /// <param name="conflict">Conflict of the latest list of changes.</param>
    /// <param name="keepsMine">Whether to store the change over the current values. Otherwise it is discarded.</param>
    internal void Resolve(RowConflict conflict, bool keepsMine)
    {
        lock (_gate)
        {
            var edit = _submitted[conflict.Index];
            var state = State with { Stored = State.Stored.Remove(edit.Key) };
            _history.Push((keepsMine, conflict.Current) switch
            {
                (false, _) => state,

                // A removed row that keeps its change is added again.
                (true, null) => edit.IsDeleted ? state : state.Put(new(Count, RowKey.Create(), null, edit.Current), state.Added.Count),
                (true, { } current) => state.Put(Rebase(edit, current), -1),
            });
            Show();
        }

        Announce(IRowSource.Everything);
    }

    /// <summary>Applies the changed values of a row to other stored values.</summary>
    /// <param name="edit">Changed row.</param>
    /// <param name="current">Stored values.</param>
    /// <returns>The changed row over these values.</returns>
    private static RowEdit Rebase(RowEdit edit, object?[] current)
    {
        var values = (object?[])current.Clone();
        for (var column = 0; column < values.Length; column++)
        {
            values[column] = edit.Changes(column) ? edit.Current[column] : values[column];
        }

        return edit with { Original = current, Current = values, Refusal = null };
    }

    /// <summary>Gets the position of a new row among the new rows.</summary>
    /// <param name="state">State of all rows.</param>
    /// <param name="key">Identity of the row.</param>
    /// <param name="expected">Where it probably is.</param>
    /// <returns>The position, or minus one when the row does not exist any more.</returns>
    private static int PositionOf(EditState state, RowKey key, int expected)
    {
        var added = state.Added;
        return expected >= 0 && expected < added.Count && added[expected].Key.Equals(key) ? expected : added.FindIndex(edit => edit.Key.Equals(key));
    }

    /// <summary>Explains why a row has no state.</summary>
    /// <param name="row">Row, or null while it is loading.</param>
    /// <returns>The message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Explain(EditRow? row) => row is { Values: null } ? Gone : Loading;

    /// <summary>Changes one cell in one step.</summary>
    /// <param name="row">Row, or null while it is loading.</param>
    /// <param name="column">Column position.</param>
    /// <param name="change">Creates the changed row.</param>
    /// <returns>What to correct, or null.</returns>
    private string? Change(EditRow? row, int column, Func<RowEdit, RowEdit> change)
    {
        if (_columns.Refusal(column) is { } refusal)
        {
            return refusal;
        }

        RowEdit changed;
        lock (_gate)
        {
            var (edit, position) = Open(row);
            if (row is null || edit is null or { IsDeleted: true })
            {
                return edit is null ? Explain(row) : "This row will be deleted. Undo the deletion to change it.";
            }

            changed = change(edit);
            _history.Push(State.Put(changed, position));
            Show();
        }

        Announce(row.Index);
        return changed.Current[column] is RejectedText rejected ? rejected.Error : null;
    }

    /// <summary>Changes consecutive rows in one step.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="adds">Whether rows after the last one are added.</param>
    /// <param name="change">Creates the changed row from the row and its distance from the first one. A null result discards the changes of the row.</param>
    /// <param name="cancellationToken">Stops loading the rows.</param>
    /// <returns>The number of rows.</returns>
    /// <exception cref="InvalidOperationException">There are too many rows for one step.</exception>
    private async ValueTask<int> WriteAsync(int first, int count, bool adds, Func<RowEdit, int, RowEdit?> change, CancellationToken cancellationToken)
    {
        if (count > MaximumRows)
        {
            throw new InvalidOperationException($"Change at most {MaximumRows:N0} rows in one step. Use a statement for more rows.");
        }

        var (stored, end) = await BlockAsync(first, count, adds, cancellationToken).ConfigureAwait(false);
        var written = 0;
        lock (_gate)
        {
            // Nothing lands after a cancellation, also when the rows have just arrived.
            cancellationToken.ThrowIfCancellationRequested();
            var state = State;
            var removed = new HashSet<RowEdit>(ReferenceEqualityComparer.Instance);
            for (var index = 0; index < count; index++)
            {
                var position = first + index - end;
                var edit = position < 0 ? Stored(state, first + index, stored[index]) : AddedOrNew(state, position, adds ? first + index : -1);
                if (edit is null)
                {
                    continue;
                }

                written++;
                if (change(edit, index) is { } next)
                {
                    state = state.Put(next, position);
                    continue;
                }

                state = position < 0 ? state with { Stored = state.Stored.Remove(edit.Key) } : state;
                _ = position >= 0 && removed.Add(edit);
            }

            _history.Push(removed.Count == 0 ? state : state with { Added = state.Added.RemoveAll(removed.Contains) });
            Show();
        }

        Announce(IRowSource.Everything);
        return written;
    }

    /// <summary>Gets a new row of a state, or creates it.</summary>
    /// <param name="state">State of all rows.</param>
    /// <param name="position">Position among the new rows.</param>
    /// <param name="index">Position of a row to create, or minus one.</param>
    /// <returns>The row, or null.</returns>
    private RowEdit? AddedOrNew(EditState state, int position, int index)
    {
        if (position < state.Added.Count)
        {
            return state.Added[position];
        }

        return index < 0 ? null : _columns.Create(index);
    }

    /// <summary>Reads the stored rows of a block. A pasted block continues in the rows after the last known one while the source still counts them.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="adds">Whether rows after the last one are created.</param>
    /// <param name="cancellationToken">Stops loading.</param>
    /// <returns>The rows, and the position after the last stored row.</returns>
    private async ValueTask<(object?[]?[] Rows, int End)> BlockAsync(int first, int count, bool adds, CancellationToken cancellationToken)
    {
        // Counting can end at any moment, so the number is read afterwards: it is exact when nothing is counted any more.
        var isCounting = _rows.HasMore;
        var end = _rows.Count;
        if (!adds || first >= end || !isCounting || !State.Added.IsEmpty)
        {
            return (await LoadAsync(first, Math.Clamp(end - first, 0, count), cancellationToken).ConfigureAwait(false), end);
        }

        var rows = await LoadAsync(first, count, cancellationToken).ConfigureAwait(false);
        var missing = Array.IndexOf(rows, null);
        return (rows, Math.Max(end, first + (missing < 0 ? count : missing)));
    }

    /// <summary>Reads stored rows, waiting only for those that are not in memory.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops loading.</param>
    /// <returns>The rows. A row that no longer exists is null.</returns>
    private async ValueTask<object?[]?[]> LoadAsync(int first, int count, CancellationToken cancellationToken)
    {
        var rows = new object?[]?[count];
        for (var index = 0; index < count; index++)
        {
            rows[index] = _rows.Loaded(first + index);
        }

        var missing = Array.IndexOf(rows, null);
        if (missing < 0)
        {
            return rows;
        }

        await foreach (var row in _rows.ScanAsync(first + missing, first + count, cancellationToken).ConfigureAwait(false))
        {
            rows[missing] = row;
            missing++;
        }

        return rows;
    }

    /// <summary>Gets the state of a stored row.</summary>
    /// <param name="state">State of all rows.</param>
    /// <param name="index">Position of the row.</param>
    /// <param name="row">Stored values, or null.</param>
    /// <returns>The changed row, the row without changes, or null for a missing row.</returns>
    private RowEdit? Stored(EditState state, int index, object?[]? row)
    {
        if (row is null)
        {
            return null;
        }

        var key = _columns.KeyOf(row);
        return state.Stored.GetValueOrDefault(key) ?? new(index, key, row, row);
    }

    /// <summary>Gets the text to edit in a cell.</summary>
    /// <param name="row">Row, or null while it is loading.</param>
    /// <param name="column">Column position.</param>
    /// <returns>The text, which is empty for a missing value, a default and a missing row.</returns>
    private string Text(EditRow? row, int column) => Open(row).Edit is { } edit ? _columns.Text(edit, column) : string.Empty;

    /// <summary>Gets the state of any row.</summary>
    /// <param name="row">Row, or null while it is loading.</param>
    /// <returns>The state, or null when the row is missing, and the position among the new rows or a negative number.</returns>
    private (RowEdit? Edit, int Position) Open(EditRow? row)
    {
        if (row is null)
        {
            return (null, -1);
        }

        var state = State;
        if (row.Values is { } values)
        {
            return (Stored(state, row.Index, values), -1);
        }

        var position = PositionOf(state, row.Key, row.Added);
        return (position < 0 ? null : state.Added[position], position);
    }

    /// <summary>Gets a new row.</summary>
    /// <param name="index">Position after the stored rows.</param>
    /// <returns>The row, or null when there is none.</returns>
    private RowEdit? Added(int index)
    {
        var added = State.Added;
        var position = index - _rows.Count;
        return position >= 0 && position < added.Count ? added[position] : null;
    }

    /// <summary>Replaces a stored row with its changed values.</summary>
    /// <param name="row">Stored values, or null.</param>
    /// <returns>The values to show, or null.</returns>
    private object?[]? Overlay(object?[]? row)
    {
        var stored = State.Stored;
        return row is not null && !stored.IsEmpty && stored.TryGetValue(_columns.KeyOf(row), out var edit) ? edit.Current : row;
    }

    /// <summary>Finds the first change that cannot be saved.</summary>
    /// <returns>The row, the column and the reason, or null when everything can be saved.</returns>
    private (RowEdit Edit, int Column, string Message)? FindProblem()
    {
        foreach (var edit in State.Edits())
        {
            if (_columns.Problem(edit) is { } problem)
            {
                return (edit, problem.Column, problem.Message);
            }
        }

        return null;
    }

    /// <summary>Adds the reason why a change cannot be stored. The caller holds the lock and announces the change afterwards.</summary>
    /// <param name="edit">Changed row.</param>
    /// <param name="column">Column that is to blame, or null when it is not known.</param>
    /// <param name="message">Reason.</param>
    /// <returns>The marked row.</returns>
    private RowEdit Mark(RowEdit edit, string? column, string message)
    {
        var marked = edit with { Refusal = (column, message) };
        _history.Replace(State.Put(marked, State.Added.IndexOf(edit)));
        Show();
        return marked;
    }

    /// <summary>Gets the position of a changed row.</summary>
    /// <param name="edit">Changed row.</param>
    /// <returns>The position, which for a stored row is the one where it was edited.</returns>
    private int Position(RowEdit edit) => edit.Original is null ? _rows.Count + State.Added.IndexOf(edit) : edit.Index;

    /// <summary>Adds a row in one step.</summary>
    /// <param name="row">New row.</param>
    /// <returns>Its position.</returns>
    private int Append(RowEdit row)
    {
        int index;
        lock (_gate)
        {
            _history.Push(State.Put(row, State.Added.Count));
            Show();
            index = Count - 1;
        }

        Announce(IRowSource.Everything);
        return index;
    }

    /// <summary>Changes the history and shows its state.</summary>
    /// <param name="move">Changes the history and reports whether the state is another one.</param>
    private void Move(Func<EditHistory, bool> move)
    {
        lock (_gate)
        {
            if (!move(_history))
            {
                return;
            }

            Show();
        }

        Announce(IRowSource.Everything);
    }

    /// <summary>Shows the present state of the history. The caller announces it after it released the lock, because handlers can use the buffer.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Show() => Volatile.Write(ref _state, _history.Current);

    /// <summary>Passes on an announcement of the stored rows.</summary>
    /// <param name="first">First changed row.</param>
    private void Forward(int first)
    {
        var count = _rows.Count;
        var moves = Interlocked.Exchange(ref _count, count) != count && !State.Added.IsEmpty;
        Announce(moves ? IRowSource.Everything : first);
    }

    /// <summary>Publishes the state.</summary>
    /// <param name="first">First changed row.</param>
    private void Announce(int first)
    {
        lock (_announcing)
        {
            if (_isClosed)
            {
                return;
            }

            var state = State;
            var summary = state.Summarize();
            if (summary != Summary.Value)
            {
                Summary.Value = summary;
            }

            if (HasChanges.Value == state.IsEmpty)
            {
                HasChanges.Value = !state.IsEmpty;
            }

            _changed.OnNext(first);
        }
    }
}
