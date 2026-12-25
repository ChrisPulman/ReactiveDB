// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Earlier states of unsaved rows.</summary>
internal sealed class EditHistory
{
    /// <summary>Steps that can be undone. States share everything that did not change.</summary>
    private const int MaximumSteps = 500;

    /// <summary>States before each step, oldest first.</summary>
    private readonly LinkedList<EditState> _past = [];

    /// <summary>Undone states, the next one on top.</summary>
    private readonly Stack<EditState> _future = [];

    /// <summary>Gets the present state.</summary>
    internal EditState Current { get; private set; } = EditState.Empty;

    /// <summary>Gets the number of steps that were made, whether they were undone or not.</summary>
    internal int Steps { get; private set; }

    /// <summary>Gets a value indicating whether a step can be undone.</summary>
    internal bool CanUndo => _past.Count != 0;

    /// <summary>Gets a value indicating whether a step can be repeated.</summary>
    internal bool CanRedo => _future.Count != 0;

    /// <summary>Makes another state current.</summary>
    /// <param name="state">State after a step.</param>
    internal void Push(EditState state)
    {
        _ = _past.AddLast(Current);
        if (_past.Count > MaximumSteps)
        {
            _past.RemoveFirst();
        }

        _future.Clear();
        Current = state;
        Steps++;
    }

    /// <summary>Replaces the present state without a step, for example to show a message.</summary>
    /// <param name="state">State.</param>
    internal void Replace(EditState state) => Current = state;

    /// <summary>Returns to the state before the last step.</summary>
    /// <returns>Whether there was one.</returns>
    internal bool Undo()
    {
        if (_past.Last is not { } last)
        {
            return false;
        }

        _future.Push(Current);
        Current = last.Value;
        _past.RemoveLast();
        return true;
    }

    /// <summary>Repeats the last undone step.</summary>
    /// <returns>Whether there was one.</returns>
    internal bool Redo()
    {
        if (!_future.TryPop(out var next))
        {
            return false;
        }

        _ = _past.AddLast(Current);
        Current = next;
        return true;
    }

    /// <summary>Forgets every change and step.</summary>
    internal void Clear()
    {
        _past.Clear();
        _future.Clear();
        Current = EditState.Empty;
    }
}
