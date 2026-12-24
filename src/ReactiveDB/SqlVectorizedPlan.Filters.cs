// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Shares aggregate-local predicates and masks within one table scan.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Original predicates, preserving the case of quoted string literals.</summary>
    private Dictionary<string, LocalFilter>? _localFilters;

    /// <summary>Binds a reduction with a private selection over the outer WHERE result.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="reader">Input column reader.</param>
    /// <param name="rows">Whether to count rows.</param>
    /// <param name="distinct">Whether to count unique values.</param>
    /// <param name="predicate">Aggregate predicate SQL.</param>
    /// <param name="lookup">Source column resolver.</param>
    /// <returns>Whether both predicate and reduction can run on batches.</returns>
    internal bool FilteredItem(string operation, (object First, object? Second) reader, bool rows, bool distinct, string predicate, Func<string, object?> lookup)
    {
        _localFilters ??= [];
        ref var filter = ref CollectionsMarshal.GetValueRefOrAddDefault(_localFilters, predicate, out _);
        if (filter is null)
        {
            if (BindPredicate(predicate, lookup) is not { } bound)
            {
                return false;
            }

            filter = new(bound);
        }

        return Register(operation, reader, rows, distinct, filter);
    }

    /// <summary>Resolves the source column before applying an optional mask.</summary>
    /// <param name="reader">Column reader.</param>
    /// <param name="text">Whether text is supported.</param>
    /// <param name="filter">Optional local predicate.</param>
    /// <returns>Input slot or minus one for unsupported expressions.</returns>
    private int ReductionSlot(object reader, bool text, LocalFilter? filter)
    {
        var slot = Slot(reader, false, text);
        if (slot < 0)
        {
            return ComputedSlot(reader, filter);
        }

        return filter is null ? slot : MaskSlot(filter, slot);
    }

    /// <summary>Shares a masked vector across all reductions of the same input.</summary>
    /// <param name="filter">Local predicate.</param>
    /// <param name="source">Column slot or minus one for COUNT(*).</param>
    /// <returns>Masked vector slot.</returns>
    private int MaskSlot(LocalFilter filter, int source)
    {
        ref var destination = ref CollectionsMarshal.GetValueRefOrAddDefault(filter.Masks, source, out var found);
        if (!found)
        {
            destination = AddSlot(-1, source < 0 ? SqlVectorizedKind.Int64 : _columns[source].Kind);
        }

        return destination;
    }

    /// <summary>Evaluates each predicate once without removing rows from the grouping domain.</summary>
    /// <param name="scan">Current typed batch.</param>
    /// <param name="run">Per-execution scratch buffers.</param>
    /// <param name="selection">Outer selection.</param>
    /// <param name="batch">Computed arithmetic lanes, when needed.</param>
    /// <param name="token">Cancellation token.</param>
    private void ApplyFilters(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, SqlComputedBatch? batch, CancellationToken token)
    {
        var matches = run.Scratch[^1];
        foreach (var filter in _localFilters!.Values)
        {
            var count = filter.Predicate.Select(scan, selection, matches, run.Scratch, _mode, (batch, run.Records), token);
            foreach (var (source, destination) in filter.Masks)
            {
                scan.Mask(source, destination, matches.AsSpan(0, count), token);
            }

            if (filter.Inputs is not null)
            {
                foreach (var (step, destination) in filter.Inputs)
                {
                    scan.Materialize(batch!, step, destination, matches.AsMemory(0, count), token);
                }
            }
        }
    }

    /// <summary>One bound predicate and its input-to-output vector mapping.</summary>
    /// <param name="predicate">Batch predicate.</param>
    private sealed class LocalFilter(SqlVectorizedPredicate predicate)
    {
        /// <summary>Gets the shared predicate.</summary>
        internal SqlVectorizedPredicate Predicate { get; } = predicate;

        /// <summary>Gets the masked destinations keyed by source slot.</summary>
        internal Dictionary<int, int> Masks { get; } = [];

        /// <summary>Gets computed inputs materialized only for matching rows.</summary>
        internal List<(int Step, int Slot)>? Inputs { get; private set; }

        /// <summary>Allocates the computed input list on first use.</summary>
        /// <returns>Computed destinations for this filter.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal List<(int Step, int Slot)> EnsureInputs() => Inputs ??= [];
    }
}
