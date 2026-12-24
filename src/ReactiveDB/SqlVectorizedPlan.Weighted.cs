// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Reduces weighted means in logical row order across successive batches.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Value and weight slots shared by aliases with identical filters.</summary>
    private List<(int First, int Second)>? _weighted;

    /// <summary>Decodes numeric batch storage in the weighted mean domain.</summary>
    /// <param name="real">Whether the input is a DOUBLE.</param>
    /// <param name="bits">Stored bits or widened integer.</param>
    /// <returns>Numeric value.</returns>
    private static double NumericLane(bool real, long bits) => real ? BitConverter.Int64BitsToDouble(bits) : bits;

    /// <summary>Accumulates only complete pairs and leaves empty groups without a result.</summary>
    /// <param name="scan">Current materialized batch.</param>
    /// <param name="run">Per-execution state.</param>
    /// <param name="selection">Physical rows selected by WHERE.</param>
    /// <param name="token">Processing cancellation.</param>
    private void ReduceWeighted(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        var width = _weighted!.Count;
        var groups = run.Tuples;
        var states = run.WeightedBuffer(width);
        var selected = selection.GetValueOrDefault().Span;
        var count = selection?.Length ?? scan.Count;
        for (var index = 0; index < width; index++)
        {
            var (first, second) = _weighted[index];
            var realValue = _columns[first].Kind == SqlVectorizedKind.Double;
            var realWeight = _columns[second].Kind == SqlVectorizedKind.Double;
            for (var lane = 0; lane < count; lane++)
            {
                VectorOperators.CheckChunk(lane, token);
                var row = selection.HasValue ? selected[lane] : lane;
                var (hasValue, value) = scan.OrderKey(first, row);
                var (hasWeight, weight) = scan.OrderKey(second, row);
                if (!hasValue || !hasWeight)
                {
                    continue;
                }

                var group = groups is null ? 0 : (int)groups.Ids[row];
                var state = states[(group * width) + index] ??= new();
                state.AddPair(NumericLane(realValue, value), NumericLane(realWeight, weight));
            }
        }
    }

    /// <summary>Retains weighted states independently of the cached plan.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets the group-major weighted means.</summary>
        internal List<SqlWeightedAverage?>? Weighted { get; private set; }

        /// <summary>Extends the accumulator list when a new batch introduces groups.</summary>
        /// <param name="width">Distinct weighted descriptors per group.</param>
        /// <returns>Writable accumulator slots for the current batch.</returns>
        internal Span<SqlWeightedAverage?> WeightedBuffer(int width)
        {
            Weighted ??= [];
            CollectionsMarshal.SetCount(Weighted, checked((Tuples?.Keys.Count ?? 1) * width));
            return CollectionsMarshal.AsSpan(Weighted);
        }
    }
}
