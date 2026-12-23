// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Walks list elements in order, allocating a stack only for recursive descent.</summary>
internal record struct SqlListCursor
{
    /// <summary>Maximum number of active parent lists.</summary>
    private const int MaximumParents = 256;

    /// <summary>Parents suspended at nested lists.</summary>
    private Stack<(IList List, int Next)>? _parents;

    /// <summary>Current list or null when exhausted.</summary>
    private IList? _list;

    /// <summary>Position of the next element.</summary>
    private int _next;

    /// <summary>Number of synthetic positions in counter-only mode.</summary>
    private int _positionCount;

    /// <summary>Whether traversal emits synthetic positions instead of list values.</summary>
    private bool _positions;

    /// <summary>Resets traversal for a new source row.</summary>
    /// <param name="value">Input list or SQL null.</param>
    internal void Reset(object? value)
    {
        _list = value is null ? null : SqlList.List(value);
        _parents?.Clear();
        _next = 0;
        _positions = false;
    }

    /// <summary>Resets traversal to emit a fixed number of synthetic positions.</summary>
    /// <param name="count">Number of positions.</param>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    internal void ResetPositions(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _list = null;
        _parents?.Clear();
        _next = 0;
        _positionCount = count;
        _positions = true;
    }

    /// <summary>Advances to the next value, preserving explicit null elements.</summary>
    /// <param name="depth">Number of list levels to expand.</param>
    /// <param name="token">Cancellation during nested traversal.</param>
    /// <param name="value">Element or padding when exhausted.</param>
    /// <returns>Whether a value was consumed.</returns>
    internal bool Move(int depth, CancellationToken token, out object? value)
    {
        if (_positions)
        {
            token.ThrowIfCancellationRequested();
            value = null;
            if (_next == _positionCount)
            {
                return false;
            }

            _next++;
            return true;
        }

        return MoveElement(depth, token, out value);
    }

    /// <summary>Advances a list expansion, resuming suspended parents when needed.</summary>
    /// <param name="depth">Maximum list levels to expand.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="value">Current element.</param>
    /// <returns>Whether an element was available.</returns>
    private bool MoveElement(int depth, CancellationToken token, out object? value)
    {
        while (_list is not null)
        {
            token.ThrowIfCancellationRequested();
            if (_next == _list.Count)
            {
                if (_parents is null || !_parents.TryPop(out var parent))
                {
                    _list = null;
                    break;
                }

                (_list, _next) = parent;
                continue;
            }

            value = _list[_next];
            _next++;
            if (depth <= (_parents?.Count ?? 0) + 1 || value is not IList child || value is byte[])
            {
                return true;
            }

            Descend(child);
        }

        value = null;
        return false;
    }

    /// <summary>Suspends the parent until the child has been consumed.</summary>
    /// <param name="child">Nested list.</param>
    /// <exception cref="FormatException">Too many parent lists.</exception>
    private void Descend(IList child)
    {
        _parents ??= new();
        if (_parents.Count == MaximumParents)
        {
            throw new FormatException("Excessive or cyclic list nesting.");
        }

        _parents.Push((_list!, _next));
        _list = child;
        _next = 0;
    }
}
