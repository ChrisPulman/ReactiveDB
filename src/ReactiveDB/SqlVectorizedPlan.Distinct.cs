// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Numeric and ordinal text distinct-count lowering and accumulation.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Internal operation identifying distinct counts.</summary>
    private const string DistinctOperation = "COUNT DISTINCT";

    /// <summary>Column slots requiring distinct sets.</summary>
    private HashSet<int>? _distinct;

    /// <summary>Adds the non-null lanes to the global distinct set.</summary>
    /// <param name="values">Selected values.</param>
    /// <param name="global">Values across all batches.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private static void AddGlobal(in VectorBatch<long> values, DistinctValues<long> global, CancellationToken token)
    {
        for (var index = 0; index < values.Count; index++)
        {
            VectorOperators.CheckChunk(index, token);
            if (values.TryRead(index, out var item))
            {
                _ = SqlReductionBudget.Add(global.Ungrouped, item, global.Budget);
            }
        }
    }

    /// <summary>Binds a numeric or ordinal text COUNT DISTINCT argument.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="reader">Input column reader.</param>
    /// <param name="filter">Optional aggregate predicate.</param>
    /// <returns>Whether a plain numeric or ordinal text column can be counted.</returns>
    private bool DistinctItem(string operation, object reader, LocalFilter? filter)
    {
        if (operation != CountOperation)
        {
            return false;
        }

        var slot = ReductionSlot(reader, true, filter);
        if (slot < 0)
        {
            return false;
        }

        _ = (_distinct ??= []).Add(slot);
        _items.Add((DistinctOperation, slot));
        return true;
    }

    /// <summary>Accumulates non-null selected values in execution-local sets.</summary>
    /// <param name="scan">Current input columns.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Selected row indices.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void AccumulateDistinct(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        foreach (var slot in _distinct!)
        {
            if (_columns[slot].Kind == SqlVectorizedKind.Text)
            {
                AccumulateTextDistinct(scan, run, slot, selection, token);
                continue;
            }

            if (_columns[slot].Kind == SqlVectorizedKind.Double)
            {
                AccumulateDoubleDistinct(scan, run, slot, selection, token);
                continue;
            }

            var sets = run.Distinct ??= new DistinctValues<long>?[_columns.Count];
            var column = sets[slot] ??= new();
            column.Reserve(run.Tuples);
            var values = new VectorBatch<long>(scan.Integers(slot), selection);
            if (_key < 0)
            {
                AddGlobal(values, column, token);
                continue;
            }

            var keys = new VectorBatch<long>(GroupKeys(scan, run), selection);
            for (var row = 0; row < values.Count; row++)
            {
                VectorOperators.CheckChunk(row, token);
                if (!values.TryRead(row, out var value))
                {
                    continue;
                }

                var seen = keys.TryRead(row, out var number) ? column.Group(number) : column.Ungrouped;
                _ = SqlReductionBudget.Add(seen, value, column.Budget);
            }
        }
    }

    /// <summary>Unique inputs for one column, with null keys stored separately from zero.</summary>
    /// <typeparam name="T">Non-null stored value type.</typeparam>
    /// <remarks>Default equality matches boxed numeric equality, including NaNs and signed zero, and is ordinal for strings.</remarks>
    private sealed class DistinctValues<T>
        where T : notnull
    {
        /// <summary>Per-key sets for non-null integral keys.</summary>
        private Dictionary<long, HashSet<T>>? _groups;

        /// <summary>Sets indexed directly by consecutive encoded tuple identifiers.</summary>
        private HashSet<T>?[] _dense = [];

        /// <summary>Gets the global or null-key set.</summary>
        internal HashSet<T> Ungrouped { get; } = [];

        /// <summary>Gets the input counter shared by all groups and batches in this reduction.</summary>
        internal SqlReductionBudget? Budget { get; } = SqlReductionBudget.Create(SqlStatementLimits.Active);

        /// <summary>Grows the tuple index only when new keys appear in a batch.</summary>
        /// <param name="tuples">Encoded key state, absent for direct integer keys.</param>
        internal void Reserve(TupleState? tuples)
        {
            const int growthFactor = 2;
            var count = tuples?.Keys.Count ?? 0;
            if (count > _dense.Length)
            {
                Array.Resize(ref _dense, Math.Max(count, _dense.Length * growthFactor));
            }
        }

        /// <summary>Gets or initializes the input set for a key.</summary>
        /// <param name="key">Non-null key.</param>
        /// <returns>Set for this group.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal HashSet<T> Group(long key) => _dense.Length != 0
            ? _dense[(int)key] ??= []
            : CollectionsMarshal.GetValueRefOrAddDefault(_groups ??= [], key, out _) ??= [];

        /// <summary>Finishes a group without creating a set for all-null arguments.</summary>
        /// <param name="key">Grouping key.</param>
        /// <returns>Non-null distinct count.</returns>
        internal long Count(long? key)
        {
            if (!key.HasValue)
            {
                return Ungrouped.Count;
            }

            if (_dense.Length != 0)
            {
                return _dense[(int)key.Value]?.Count ?? 0;
            }

            return _groups is not null && _groups.TryGetValue(key.Value, out var seen) ? seen.Count : 0L;
        }
    }

    /// <summary>Distinct values retained across batches in one execution.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets distinct integral values indexed by column and nullable grouping key.</summary>
        internal DistinctValues<long>?[]? Distinct { get; set; }
    }
}
