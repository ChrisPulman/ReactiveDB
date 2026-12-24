// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates double distinct counts using the equality of boxed SQL inputs.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Adds selected non-null double lanes to execution-local sets.</summary>
    /// <param name="scan">Current input batch.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Double column slot.</param>
    /// <param name="selection">Optional selected physical rows.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void AccumulateDoubleDistinct(SqlVectorizedScan scan, Run run, int slot, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        var sets = run.DoubleDistinct ??= new DistinctValues<double>?[_columns.Count];
        var column = sets[slot] ??= new();
        column.Reserve(run.Tuples);
        var values = new VectorBatch<double>(scan.Doubles(slot), selection);
        var keys = _key < 0 ? default : new VectorBatch<long>(GroupKeys(scan, run), selection);
        for (var row = 0; row < values.Count; row++)
        {
            VectorOperators.CheckChunk(row, token);
            if (!values.TryRead(row, out var value))
            {
                continue;
            }

            var seen = _key < 0 || !keys.TryRead(row, out var key) ? column.Ungrouped : column.Group(key);
            _ = SqlReductionBudget.Add(seen, value, column.Budget);
        }
    }

    /// <summary>Double distinct values retained across batches in one execution.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets double values indexed by column and nullable grouping key.</summary>
        internal DistinctValues<double>?[]? DoubleDistinct { get; set; }
    }
}
