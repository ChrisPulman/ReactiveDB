// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Stores percentage query rows in pooled blocks owned by one enumeration.</summary>
/// <typeparam name="T">Projected or source row.</typeparam>
internal sealed class SqlPercentageBuffer<T> : IDisposable
{
    /// <summary>Number of row slots per block.</summary>
    internal const int BlockSize = 256;

    /// <summary>Blocks in source order. Consumed blocks are returned as the cursor advances.</summary>
    private readonly List<T[]> _blocks = [];

    /// <summary>Captured statement limits, shared by all additions to this buffer.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>First block still owned by this enumeration.</summary>
    private int _first;

    /// <summary>Gets the number of retained input positions before output starts.</summary>
    internal int Count { get; private set; }

    /// <summary>Clears and returns remaining blocks on completion, failure or early disposal.</summary>
    public void Dispose()
    {
        while (_first < _blocks.Count)
        {
            ReleaseFirst();
        }
    }

    /// <summary>Appends a row without copying any previous rows.</summary>
    /// <param name="item">Source value.</param>
    internal void Add(T item)
    {
        _limits.CheckBuffer(Count + 1L);
        var slot = Count % BlockSize;
        if (slot == 0)
        {
            _ = _blocks.EnsureCapacity(_blocks.Count + 1);
            _blocks.Add(ArrayPool<T>.Shared.Rent(BlockSize));
        }

        _blocks[^1][slot] = item;
        Count = checked(Count + 1);
    }

    /// <summary>Returns complete blocks beyond the requested page before yielding the first result.</summary>
    /// <param name="count">Number of positions in the page.</param>
    internal void KeepPrefix(int count)
    {
        var blocks = count == 0 ? 0 : ((count - 1) / BlockSize) + 1;
        while (_blocks.Count > blocks)
        {
            var block = _blocks[^1];
            _blocks.RemoveAt(_blocks.Count - 1);
            ArrayPool<T>.Shared.Return(block, clearArray: true);
        }

        Count = count;
    }

    /// <summary>Consumes the next position, optionally selecting another row from the remaining suffix.</summary>
    /// <param name="index">Next consecutive position to retire.</param>
    /// <param name="pick">Selected position at or after the cursor.</param>
    /// <returns>Selected row before retiring the cursor slot.</returns>
    internal T Take(int index, int pick)
    {
        var block = _blocks[_first];
        var slot = index % BlockSize;
        var selected = _blocks[pick / BlockSize];
        var position = pick % BlockSize;
        var value = selected[position];
        selected[position] = block[slot];
        block[slot] = default!;
        if (slot == BlockSize - 1)
        {
            ReleaseFirst();
        }

        return value;
    }

    /// <summary>Returns the oldest block and discards the reference before any further reads.</summary>
    private void ReleaseFirst()
    {
        var block = _blocks[_first];
        _blocks[_first] = [];
        _first++;
        ArrayPool<T>.Shared.Return(block, clearArray: true);
    }
}
