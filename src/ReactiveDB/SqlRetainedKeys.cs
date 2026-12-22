// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Owns pooled computed ordering keys for the rows retained by one execution.</summary>
internal sealed class SqlRetainedKeys : IDisposable
{
    /// <summary>Computed instruction indices in ordering ordinal order.</summary>
    private readonly int[] _steps;

    /// <summary>Flat, slot-major ordering keys.</summary>
    private long?[] _keys;

    /// <summary>Initializes a new instance of the <see cref="SqlRetainedKeys"/> class.</summary>
    /// <param name="steps">Nonempty computed ordering instruction indices.</param>
    /// <exception cref="ArgumentNullException">Missing steps.</exception>
    /// <exception cref="ArgumentException">Empty step list.</exception>
    internal SqlRetainedKeys(int[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Length == 0)
        {
            throw new ArgumentException("At least one ordering instruction is required.", nameof(steps));
        }

        _steps = steps;
        _keys = ArrayPool<long?>.Shared.Rent(steps.Length);
    }

    /// <summary>Gets the free slot for an incoming row, reused until the row is accepted.</summary>
    internal int Candidate { get; private set; }

    /// <summary>Clears and returns the retained-key buffer.</summary>
    public void Dispose()
    {
        var keys = _keys;
        _keys = [];
        if (keys.Length != 0)
        {
            ArrayPool<long?>.Shared.Return(keys, clearArray: true);
        }
    }

    /// <summary>Recycles an evicted slot or extends the prefix by one row.</summary>
    /// <param name="slot">Next writable slot.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Advance(int slot) => Candidate = slot;

    /// <summary>Copies all computed ordering keys into a retained row slot.</summary>
    /// <param name="slot">Dense zero-based retained row slot.</param>
    /// <param name="computed">Computed values for the current batch.</param>
    /// <param name="physical">Physical source row within the current batch.</param>
    internal void Write(int slot, SqlComputedBatch computed, int physical)
    {
        ObjectDisposedException.ThrowIf(_keys.Length == 0, this);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        var required = checked((slot + 1) * _steps.Length);
        if (required > _keys.Length)
        {
            var capacity = (int)Math.Min(Array.MaxLength, Math.Max((long)required, (long)_keys.Length + _keys.Length));
            var replacement = ArrayPool<long?>.Shared.Rent(capacity);
            _keys.CopyTo(replacement, 0);
            ArrayPool<long?>.Shared.Return(_keys, clearArray: true);
            _keys = replacement;
        }

        var offset = required - _steps.Length;
        for (var ordinal = 0; ordinal < _steps.Length; ordinal++)
        {
            var key = computed.OrderKey(_steps[ordinal], physical);
            _keys[offset + ordinal] = key.Valid ? key.Bits : null;
        }
    }

    /// <summary>Reads a previously written retained ordering key.</summary>
    /// <param name="slot">Retained row slot.</param>
    /// <param name="ordinal">Computed ordering ordinal.</param>
    /// <returns>The raw numeric bits or SQL null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal long? Read(int slot, int ordinal) => _keys[checked((slot * _steps.Length) + ordinal)];
}
