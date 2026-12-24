// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Stores frame values and two monotone queues in a single pooled ring.</summary>
internal record struct IntegerWindowBuffer : IDisposable
{
    /// <summary>Initial rental limit even when the requested frame is very large.</summary>
    private const int InitialCapacity = 64;

    /// <summary>Logical capacity of all three rings.</summary>
    private readonly int _width;

    /// <summary>One column per ring. Only initialized positions are read.</summary>
    private Slot[] _slots;

    /// <summary>Oldest row.</summary>
    private int _head;

    /// <summary>Physical frame size.</summary>
    private int _rows;

    /// <summary>Valid row count.</summary>
    private int _count;

    /// <summary>Exact total for a frame of at most Int32.MaxValue rows.</summary>
    private long _sum;

    /// <summary>First minimum candidate.</summary>
    private int _low;

    /// <summary>First maximum candidate.</summary>
    private int _high;

    /// <summary>Number of minimum candidates.</summary>
    private int _lows;

    /// <summary>Number of maximum candidates.</summary>
    private int _highs;

    /// <summary>Initializes a new instance of the <see cref="IntegerWindowBuffer"/> struct.</summary>
    /// <param name="width">Validated frame capacity.</param>
    internal IntegerWindowBuffer(int width)
    {
        _width = width;
        _slots = ArrayPool<Slot>.Shared.Rent(Math.Min(width, InitialCapacity));
    }

    /// <summary>Gets a detached result before the oldest row expires.</summary>
    internal readonly IntegerWindow Current => _count == 0
        ? new(_rows, 0, null, null, null)
        : new(_rows, _count, _sum, _slots[_low].Minimum, _slots[_high].Maximum);

    /// <inheritdoc/>
    public void Dispose()
    {
        var slots = _slots;
        _slots = [];
        ArrayPool<Slot>.Shared.Return(slots);
    }

    /// <summary>Appends one row, retaining equal extrema until each occurrence expires.</summary>
    /// <param name="value">Selected value or null.</param>
    internal void Add(int? value)
    {
        if (_rows == _slots.Length)
        {
            // Growth precedes the first eviction, so all three rings still start at zero.
            var larger = ArrayPool<Slot>.Shared.Rent((int)Math.Min(_width, (long)_rows + _rows));
            _slots.AsSpan().CopyTo(larger);
            ArrayPool<Slot>.Shared.Return(_slots);
            _slots = larger;
        }

        _slots[Position(_head, _rows)].Value = value;
        _rows++;
        if (value is not { } number)
        {
            return;
        }

        _count++;
        _sum += number;
        while (_lows > 0 && _slots[Position(_low, _lows - 1)].Minimum > number)
        {
            _lows--;
        }

        while (_highs > 0 && _slots[Position(_high, _highs - 1)].Maximum < number)
        {
            _highs--;
        }

        _slots[Position(_low, _lows)].Minimum = number;
        _lows++;
        _slots[Position(_high, _highs)].Maximum = number;
        _highs++;
    }

    /// <summary>Expires the oldest row and any candidates it owns.</summary>
    internal void RemoveFirst()
    {
        var value = _slots[_head].Value;
        _head = Position(_head, 1);
        _rows--;
        if (value is not { } number)
        {
            return;
        }

        _count--;
        _sum -= number;
        if (_slots[_low].Minimum == number)
        {
            _low = Position(_low, 1);
            _lows--;
        }

        if (_slots[_high].Maximum != number)
        {
            return;
        }

        _high = Position(_high, 1);
        _highs--;
    }

    /// <summary>Wraps once without signed overflow.</summary>
    /// <param name="head">Ring start.</param>
    /// <param name="offset">Logical distance.</param>
    /// <returns>Physical slot.</returns>
    private readonly int Position(int head, int offset)
    {
        var index = (long)head + offset;
        return (int)(index >= _width ? index - _width : index);
    }

    /// <summary>Independent entries for the three queues.</summary>
    private struct Slot
    {
        /// <summary>Gets or sets the original nullable sample.</summary>
        internal int? Value { get; set; }

        /// <summary>Gets or sets the increasing queue entry.</summary>
        internal int Minimum { get; set; }

        /// <summary>Gets or sets the decreasing queue entry.</summary>
        internal int Maximum { get; set; }
    }
}
