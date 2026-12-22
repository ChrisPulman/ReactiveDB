// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Grouped floating-point reductions.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Reduces selected DOUBLE lanes by nullable integral key in input order.</summary>
    /// <param name="keys">Selected group keys.</param>
    /// <param name="values">Selected values.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Value column.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void GroupDoubles(in VectorBatch<long> keys, in VectorBatch<double> values, Run run, int slot, CancellationToken token)
    {
        var columns = run.DoubleGroups ??= new DoubleColumn?[_columns.Count];
        var groups = columns[slot] ??= new();
        if (run.Tuples is { } tuples)
        {
            groups.Reserve(tuples.Keys.Count);
        }

        var sum = _sums[slot];
        var extrema = _extrema[slot];
        for (var row = 0; row < values.Count; row++)
        {
            VectorOperators.CheckChunk(row, token);
            ref var group = ref groups.Get(keys, row);
            if (values.TryRead(row, out var value))
            {
                group.Add(value, sum, extrema);
            }
        }
    }

    /// <summary>Aggregate state without per-group scan or selection buffers.</summary>
    private record struct DoubleGroup
    {
        /// <summary>First extrema in SQL comparison order.</summary>
        private SqlDoubleExtrema _extrema;

        /// <summary>Sum in the SQL decimal domain with an exceptional floating tail.</summary>
        private SqlFloatingSum _sum;

        /// <summary>Number of non-null values.</summary>
        private long _count;

        /// <summary>Accumulates one valid lane.</summary>
        /// <param name="value">Input value.</param>
        /// <param name="sum">Whether decimal accumulation is required.</param>
        /// <param name="extrema">Whether extrema are required.</param>
        internal void Add(double value, bool sum, bool extrema)
        {
            _count++;
            if (sum)
            {
                _sum.Add(value);
            }

            if (extrema)
            {
                _extrema.Add(value);
            }
        }

        /// <summary>Finishes one aggregate over this group.</summary>
        /// <param name="operation">Bound aggregate.</param>
        /// <returns>SQL result including null for empty inputs other than counts.</returns>
        internal readonly object? Result(string operation) => operation switch
        {
            CountOperation => _count,
            _ when _count == 0 => null,
            SumOperation => _sum.Value,
            AverageOperation => _sum.Average(_count),
            "MIN" => _extrema.Minimum,
            _ => _extrema.Maximum,
        };
    }

    /// <summary>One reduction column indexed by unboxed integral keys.</summary>
    private sealed class DoubleColumn
    {
        /// <summary>States for non-null keys.</summary>
        private readonly Dictionary<long, DoubleGroup> _groups = [];

        /// <summary>Dense state for encoded tuples, empty for native integer grouping.</summary>
        private DoubleGroup[] _dense = [];

        /// <summary>Separate null group, independent of every integral key.</summary>
        private DoubleGroup _missing;

        /// <summary>Ensures all observed tuple identifiers have initialized state.</summary>
        /// <param name="count">Distinct tuple count so far.</param>
        internal void Reserve(int count)
        {
            if (count <= _dense.Length)
            {
                return;
            }

            var states = ArrayPool<DoubleGroup>.Shared.Rent(count);
            _dense.CopyTo(states, 0);
            states.AsSpan(_dense.Length).Clear();
            Release();
            _dense = states;
        }

        /// <summary>Returns rented numeric state after cancellation, failure or completion.</summary>
        internal void Release()
        {
            if (_dense.Length == 0)
            {
                return;
            }

            ArrayPool<DoubleGroup>.Shared.Return(_dense, clearArray: true);
            _dense = [];
        }

        /// <summary>Gets the state for one selected row.</summary>
        /// <param name="keys">Grouping column.</param>
        /// <param name="row">Logical row.</param>
        /// <returns>A reference valid until the next dictionary change.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal ref DoubleGroup Get(in VectorBatch<long> keys, int row)
        {
            if (!keys.TryRead(row, out var key))
            {
                return ref _missing;
            }

            return ref (_dense.Length != 0 ? ref _dense[key] : ref CollectionsMarshal.GetValueRefOrAddDefault(_groups, key, out _));
        }

        /// <summary>Reads a completed reduction for an observed key.</summary>
        /// <param name="key">Group key.</param>
        /// <param name="operation">Requested reduction.</param>
        /// <returns>Result for this group.</returns>
        internal object? Result(long? key, string operation)
        {
            if (_dense.Length != 0)
            {
                return _dense[key.GetValueOrDefault()].Result(operation);
            }

            return key.HasValue ? _groups[key.Value].Result(operation) : _missing.Result(operation);
        }
    }

    /// <summary>Floating-point states retained across batches.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets grouped DOUBLE states only when needed.</summary>
        internal DoubleColumn?[]? DoubleGroups { get; set; }
    }
}
