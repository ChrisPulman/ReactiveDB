// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Encodes selected grouping tuples once for all reductions in a batch.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Ordered group slots for text and multi-column keys.</summary>
    private List<int>? _tupleSlots;

    /// <summary>Gets physical group identifiers or the original single integer key.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="run">Per-execution state.</param>
    /// <returns>Keys indexed by physical row before selection.</returns>
    private VectorColumn<long> GroupKeys(SqlVectorizedScan scan, Run run) =>
        run.Tuples is { } tuples ? VectorColumns.Flat<long>(tuples.Ids.AsMemory(0, scan.Count), null) : scan.Integers(_key);

    /// <summary>Interns only qualifying tuples, preserving their first appearance across batches.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="run">Grouping state for this execution.</param>
    /// <param name="selection">Selected physical rows or the entire batch.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void EncodeGroups(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        if (_tupleSlots is not { } slots)
        {
            var keys = new VectorBatch<long>(scan.Integers(_key), selection);
            (run.Numeric ??= new()).CountRows(keys, token);
            return;
        }

        EncodeTuples(scan, run, selection, slots, token);
    }

    /// <summary>Registers composite keys before any dependent state is allocated.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="run">Per-execution state.</param>
    /// <param name="selection">Physical rows passing the predicate.</param>
    /// <param name="slots">Columns forming a key in grouping order.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void EncodeTuples(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, List<int> slots, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
        var tuples = run.Tuples ??= new(slots.Count, GroupComparer(slots));
        var lookup = tuples.Index.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();
        var selected = selection.GetValueOrDefault().Span;
        var count = selection?.Length ?? scan.Count;
        for (var index = 0; index < count; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = selection.HasValue ? selected[index] : index;
            for (var position = 0; position < slots.Count; position++)
            {
                var slot = slots[position];
                if (_columns[slot].Kind == SqlVectorizedKind.Text)
                {
                    tuples.Buffer[position] = new(null, scan.Texts(slot)[row]);
                }
                else
                {
                    var (valid, value) = scan.OrderKey(slot, row);
                    tuples.Buffer[position] = new(valid ? value : null, null);
                }
            }

            if (!lookup.TryGetValue(tuples.Buffer, out var id))
            {
                id = tuples.Keys.Count;
                limits.CheckBuffer(id + 1L);
                var key = tuples.Buffer.AsSpan().ToArray();
                tuples.Index.Add(key, id);
                tuples.Keys.Add((key, 0));
            }

            CollectionsMarshal.AsSpan(tuples.Keys)[id].Rows++;
            tuples.Ids[row] = id;
        }
    }

    /// <summary>Restores typed key columns ahead of the aggregate slots.</summary>
    /// <param name="run">Completed execution.</param>
    /// <param name="group">First appearance ordinal.</param>
    /// <param name="values">Output slots.</param>
    private void CopyGroupKey(Run run, int group, object?[] values)
    {
        var key = run.Tuples!.Keys[group].Key;
        for (var index = 0; index < key.Length; index++)
        {
            var kind = _columns[_tupleSlots![index]].Kind;
            values[index] = kind == SqlVectorizedKind.Text ? key[index].Text : Box(key[index].Number, kind);
        }
    }

    /// <summary>Uses the shared comparer unless a key needs floating point normalization.</summary>
    /// <param name="slots">Ordered grouping slots.</param>
    /// <returns>Comparer for this layout.</returns>
    private SqlGroupCell.Comparer GroupComparer(List<int> slots)
    {
        bool[]? floating = null;
        for (var position = 0; position < slots.Count; position++)
        {
            if (_columns[slots[position]].Kind == SqlVectorizedKind.Double)
            {
                (floating ??= new bool[slots.Count])[position] = true;
            }
        }

        return floating is null ? TupleState.Equality : new SqlGroupCell.Comparer(floating);
    }

    /// <summary>Per-execution group dictionary and reusable lane storage.</summary>
    /// <param name="width">Number of grouping expressions.</param>
    /// <param name="comparer">Key equality for this layout.</param>
    private sealed class TupleState(int width, SqlGroupCell.Comparer comparer)
    {
        /// <summary>Shared stateless comparer for all tuple dictionaries.</summary>
        internal static readonly SqlGroupCell.Comparer Equality = new();

        /// <summary>Gets the reusable candidate tuple.</summary>
        internal SqlGroupCell[] Buffer { get; } = new SqlGroupCell[width];

        /// <summary>Gets the retained group keys in first-appearance order.</summary>
        internal List<(SqlGroupCell[] Key, long Rows)> Keys { get; } = [];

        /// <summary>Gets group identifiers by key.</summary>
        internal Dictionary<SqlGroupCell[], int> Index { get; } =
#if NET11_0_OR_GREATER
            [with(comparer)];
#else
            new(comparer);
#endif

        /// <summary>Gets group identifiers by physical row for the current batch.</summary>
        internal long[] Ids { get; } = ArrayPool<long>.Shared.Rent(SqlVectorizedScan.Capacity);
    }

    /// <summary>Counts selected rows without reducing a synthetic column of zeroes.</summary>
    private sealed class NumericGroups
    {
        /// <summary>First-appearance position of each non-null key.</summary>
        private readonly Dictionary<long, int> _slots = [];

        /// <summary>Position of the null group once encountered.</summary>
        private int _missing = -1;

        /// <summary>Gets ordered numeric groups and their row counts.</summary>
        internal List<(long? Key, long Rows)> Keys { get; } = [];

        /// <summary>Registers each selected row before dependent reductions run.</summary>
        /// <param name="keys">Selected grouping keys.</param>
        /// <param name="token">Cancellation between chunks.</param>
        internal void CountRows(in VectorBatch<long> keys, CancellationToken token)
        {
            var limits = SqlStatementLimits.Active;
            for (var row = 0; row < keys.Count; row++)
            {
                VectorOperators.CheckChunk(row, token);
                int slot;
                if (keys.TryRead(row, out var key))
                {
                    if (Keys.Count == limits.BufferRows && !_slots.ContainsKey(key))
                    {
                        limits.CheckBuffer(Keys.Count + 1L);
                    }

                    ref var position = ref CollectionsMarshal.GetValueRefOrAddDefault(_slots, key, out var exists);
                    position = exists ? position : Register(key);
                    slot = position;
                }
                else
                {
                    _missing = _missing < 0 ? Register(null) : _missing;
                    slot = _missing;
                }

                CollectionsMarshal.AsSpan(Keys)[slot].Rows++;
            }
        }

        /// <summary>Validates the group limit before retaining a new key.</summary>
        /// <param name="key">First occurrence of a grouping key.</param>
        /// <returns>Position in encounter order.</returns>
        private int Register(long? key)
        {
            var slot = Keys.Count;
            SqlStatementLimits.Active.CheckBuffer(slot + 1L);
            Keys.Add((key, 0));
            return slot;
        }
    }

    /// <summary>Tuple state is isolated between executions.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets ordered single-column numeric groups.</summary>
        internal NumericGroups? Numeric { get; set; }

        /// <summary>Gets or sets the optional tuple dictionary.</summary>
        internal TupleState? Tuples { get; set; }
    }
}
