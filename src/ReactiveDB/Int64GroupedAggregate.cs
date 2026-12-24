// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Grouped SUM, COUNT, MIN and MAX over integer key and value batches, with groups in first-appearance order.</summary>
/// <remarks>Null keys form one group. A group exists once any row carries its key, even when every value is null.</remarks>
internal sealed class Int64GroupedAggregate
{
    /// <summary>Initial number of group states.</summary>
    private const int InitialCapacity = 16;

    /// <summary>Capacity multiplier when the group states fill.</summary>
    private const int GrowthFactor = 2;

    /// <summary>Limit captured for this reduction across all batches.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Slot of each non-null key.</summary>
    private readonly Dictionary<long, int> _slots = [];

    /// <summary>Keys in first-appearance order.</summary>
    private readonly List<long?> _keys = [];

    /// <summary>Aggregate state per slot.</summary>
    private Int64Aggregate[] _states = new Int64Aggregate[InitialCapacity];

    /// <summary>Slot of the null key, or negative before it appears.</summary>
    private int _nullSlot = -1;

    /// <summary>Gets the number of groups.</summary>
    internal int Count => _keys.Count;

    /// <summary>Gets the stored key and completed reduction without copying other groups.</summary>
    /// <param name="slot">Position in first-appearance order.</param>
    internal (long? Key, Int64Reduction Reduction) this[int slot] => (_keys[slot], _states[slot].Result);

    /// <summary>Accumulates one pair of aligned key and value batches.</summary>
    /// <param name="keys">Grouping keys.</param>
    /// <param name="values">Aggregated values with the same logical row count.</param>
    /// <param name="mode">Implementation to use.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <exception cref="ArgumentException">The batches have different logical row counts.</exception>
    /// <remarks>The vector path reduces a constant key batch with the vector kernels and resolves dictionary keys once per entry.</remarks>
    internal void Add(in VectorBatch<long> keys, in VectorBatch<long> values, VectorExecution mode, CancellationToken cancellationToken)
    {
        if (keys.Count != values.Count)
        {
            throw new ArgumentException("Key and value batches must have the same logical row count.", nameof(values));
        }

        var column = keys.Column;
        if (mode == VectorExecution.Vector && column.Encoding == VectorEncoding.Constant)
        {
            AddConstant(keys, values, cancellationToken);
            return;
        }

        if (mode == VectorExecution.Vector && column.Encoding == VectorEncoding.Dictionary && column.Values.Length <= VectorKernels.DictionaryFilterLimit)
        {
            AddDictionary(keys, values, cancellationToken);
            return;
        }

        for (var row = 0; row < keys.Count; row++)
        {
            VectorOperators.CheckChunk(row, cancellationToken);
            Accumulate(values, row, Slot(keys.TryRead(row, out var key) ? key : null));
        }
    }

    /// <summary>Materializes every group in first-appearance order.</summary>
    /// <returns>Keys and statistics.</returns>
    internal (long? Key, Int64Reduction Reduction)[] ToArray()
    {
        var results = new (long? Key, Int64Reduction Reduction)[_keys.Count];
        for (var slot = 0; slot < results.Length; slot++)
        {
            results[slot] = this[slot];
        }

        return results;
    }

    /// <summary>Reduces a batch whose rows all share one key with the vector kernels.</summary>
    /// <param name="keys">Constant keys.</param>
    /// <param name="values">Aligned values.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    private void AddConstant(in VectorBatch<long> keys, in VectorBatch<long> values, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (keys.Count == 0)
        {
            return;
        }

        var column = keys.Column;
        var slot = Slot(column.NullConstant ? null : column.Start);
        VectorOperators.Reduce(values, VectorExecution.Vector, ref _states[slot], cancellationToken);
    }

    /// <summary>Resolves each dictionary entry to a group once per batch.</summary>
    /// <param name="keys">Dictionary keys.</param>
    /// <param name="values">Aligned values.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    private void AddDictionary(in VectorBatch<long> keys, in VectorBatch<long> values, CancellationToken cancellationToken)
    {
        var column = keys.Column;
        Span<int> resolved = stackalloc int[VectorKernels.DictionaryFilterLimit];
        resolved = resolved[..column.Values.Length];
        resolved.Fill(-1);
        var codes = column.Codes.Span;
        var entries = column.Values.Span;
        for (var row = 0; row < keys.Count; row++)
        {
            VectorOperators.CheckChunk(row, cancellationToken);
            var physical = keys.Physical(row);
            if (!column.IsValid(physical))
            {
                Accumulate(values, row, Slot(null));
                continue;
            }

            ref var slot = ref resolved[codes[physical]];
            slot = slot < 0 ? Slot(entries[codes[physical]]) : slot;
            Accumulate(values, row, slot);
        }
    }

    /// <summary>Adds one logical value row to a group.</summary>
    /// <param name="values">Value batch.</param>
    /// <param name="row">Logical row.</param>
    /// <param name="slot">Group slot.</param>
    private void Accumulate(in VectorBatch<long> values, int row, int slot)
    {
        if (values.TryRead(row, out var value))
        {
            _states[slot].Add(value);
        }
    }

    /// <summary>Finds or creates the slot of a key.</summary>
    /// <param name="key">Grouping key, or null.</param>
    /// <returns>Slot index.</returns>
    private int Slot(long? key)
    {
        if (key is not { } value)
        {
            _nullSlot = _nullSlot < 0 ? Create(null) : _nullSlot;
            return _nullSlot;
        }

        if (_keys.Count == _limits.BufferRows && !_slots.ContainsKey(value))
        {
            _limits.CheckBuffer(_keys.Count + 1L);
        }

        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_slots, value, out var exists);
        slot = exists ? slot : Create(value);
        return slot;
    }

    /// <summary>Appends a new group.</summary>
    /// <param name="key">Grouping key.</param>
    /// <returns>New slot index.</returns>
    private int Create(long? key)
    {
        var slot = _keys.Count;
        _limits.CheckBuffer(slot + 1L);
        if (slot == _states.Length)
        {
            Array.Resize(ref _states, slot * GrowthFactor);
        }

        _keys.Add(key);
        return slot;
    }
}
