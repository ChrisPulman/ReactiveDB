// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>The definition of a table while a person changes it, with every earlier state.</summary>
/// <param name="dialect">Rules of the source.</param>
/// <param name="stored">Definition in the source, or null for a new table.</param>
/// <param name="current">First requested definition.</param>
internal sealed class TableDesign(ISqlDialect dialect, TableModel? stored, TableModel current)
{
    /// <summary>Earlier definitions, latest last.</summary>
    private readonly Stack<TableModel> _undo = new();

    /// <summary>Definitions that were undone, next one last.</summary>
    private readonly Stack<TableModel> _redo = new();

    /// <summary>Place that changed last. More changes there belong to the same step.</summary>
    private string? _place;

    /// <summary>Gets the rules of the source.</summary>
    internal ISqlDialect Dialect { get; } = dialect;

    /// <summary>Gets the definition in the source, or null for a new table.</summary>
    internal TableModel? Stored { get; private set; } = stored;

    /// <summary>Gets the requested definition.</summary>
    internal TableModel Current { get; private set; } = current;

    /// <summary>Gets a value indicating whether the definition was changed.</summary>
    internal bool IsChanged => _undo.Count != 0;

    /// <summary>Gets a value indicating whether a change can be undone.</summary>
    internal bool CanUndo => _undo.Count != 0;

    /// <summary>Gets a value indicating whether an undone change can be made again.</summary>
    internal bool CanRedo => _redo.Count != 0;

    /// <summary>Gets or sets the action that runs after each change.</summary>
    internal Action? Changed { get; set; }

    /// <summary>Gets a value indicating whether columns can be placed between stored ones.</summary>
    internal bool CanPlaceColumns => Stored is null || Has(DialectFeatures.ColumnOrder);

    /// <summary>Reports whether the source supports a feature.</summary>
    /// <param name="feature">Feature.</param>
    /// <returns>Whether it is supported.</returns>
    internal bool Has(DialectFeatures feature) => (Dialect.Features & feature) != 0;

    /// <summary>Changes the definition.</summary>
    /// <param name="place">Place of the change, such as one text field. Each change there replaces the previous one, so that typing is one step. Null for a step of its own.</param>
    /// <param name="change">Creates the new definition from the one before this step.</param>
    internal void Edit(string? place, Func<TableModel, TableModel> change)
    {
        var continues = place is not null && place == _place && _undo.Count != 0;
        var start = continues ? _undo.Peek() : Current;
        var next = change(start);
        if (ReferenceEquals(next, Current))
        {
            return;
        }

        if (!continues)
        {
            _undo.Push(Current);
        }
        else if (ReferenceEquals(next, start))
        {
            // The step went back to where it started.
            _ = _undo.Pop();
        }

        _redo.Clear();
        _place = continues && ReferenceEquals(next, start) ? null : place;
        Current = next;
        Changed?.Invoke();
    }

    /// <summary>Ends the current step, so that the next change at the same place can be undone alone.</summary>
    internal void EndStep() => _place = null;

    /// <summary>Returns to the previous definition.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Undo() => Move(_undo, _redo);

    /// <summary>Makes the change that was undone last again.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Redo() => Move(_redo, _undo);

    /// <summary>Drops every change and starts from a stored definition.</summary>
    /// <param name="table">Definition in the source.</param>
    internal void Load(TableModel table)
    {
        _undo.Clear();
        _redo.Clear();
        _place = null;
        Stored = table;
        Current = table;
        Changed?.Invoke();
    }

    /// <summary>Takes over a newer reading of the same stored definition, with its current number of rows.</summary>
    /// <param name="table">Definition in the source.</param>
    internal void Refresh(TableModel table) => Stored = table;

    /// <summary>Drops every change.</summary>
    internal void Discard()
    {
        if (_undo.Count == 0)
        {
            return;
        }

        var first = _undo.ToArray()[^1];
        _undo.Clear();
        _redo.Clear();
        _place = null;
        Current = first;
        Changed?.Invoke();
    }

    /// <summary>Keeps the requested changes while the table in the source changed, for example because only the first steps of a script succeeded.</summary>
    /// <param name="table">Definition that is in the source now.</param>
    internal void Rebase(TableModel table)
    {
        var next = DesignMerge.Merge(Stored ?? table, table, Current);
        _undo.Clear();
        _redo.Clear();
        _undo.Push(table);
        _place = null;
        Stored = table;
        Current = next;
        Changed?.Invoke();
    }

    /// <summary>Moves one definition between the stacks.</summary>
    /// <param name="from">Stack that gives the definition.</param>
    /// <param name="to">Stack that receives the current one.</param>
    private void Move(Stack<TableModel> from, Stack<TableModel> to)
    {
        if (!from.TryPop(out var next))
        {
            return;
        }

        to.Push(Current);
        Current = next;
        _place = null;
        Changed?.Invoke();
    }
}
