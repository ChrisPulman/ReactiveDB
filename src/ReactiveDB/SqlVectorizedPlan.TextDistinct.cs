// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates ordinal text distinct counts without materializing rows.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Resolves a text distinct set by the physical row's nullable integral key.</summary>
    /// <param name="keys">Physical nullable grouping keys.</param>
    /// <param name="column">Text distinct state.</param>
    /// <param name="row">Physical row index.</param>
    /// <returns>The set for the non-null or null group.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static HashSet<string> TextDistinctGroup(in VectorBatch<long> keys, DistinctValues<string> column, int row) =>
        keys.TryRead(row, out var key) ? column.Group(key) : column.Ungrouped;

    /// <summary>Reads the execution-local distinct count in the column's storage domain.</summary>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Input column slot.</param>
    /// <param name="key">Integral group key, or null for the null group or global count.</param>
    /// <returns>Non-null distinct count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private long DistinctCount(Run run, int slot, long? key) =>
        _columns[slot].Kind switch
        {
            SqlVectorizedKind.Text => run.TextDistinct![slot]!.Count(key),
            SqlVectorizedKind.Double => run.DoubleDistinct![slot]!.Count(key),
            _ => run.Distinct![slot]!.Count(key),
        };

    /// <summary>Adds selected non-null text lanes to ordinal execution-local sets.</summary>
    /// <param name="scan">Current input batch.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Text column slot.</param>
    /// <param name="selection">Optional selected physical rows.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void AccumulateTextDistinct(SqlVectorizedScan scan, Run run, int slot, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        var sets = run.TextDistinct ??= new DistinctValues<string>?[_columns.Count];
        var column = sets[slot] ??= new();
        column.Reserve(run.Tuples);
        var values = scan.Texts(slot);
        var candidates = selection.GetValueOrDefault().Span;
        var count = selection?.Length ?? scan.Count;
        var keys = _key < 0 ? default : new VectorBatch<long>(GroupKeys(scan, run), null);
        for (var index = 0; index < count; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = selection.HasValue ? candidates[index] : index;
            if (values[row] is not { } value)
            {
                continue;
            }

            var seen = _key < 0 ? column.Ungrouped : TextDistinctGroup(keys, column, row);
            _ = SqlReductionBudget.Add(seen, value, column.Budget);
        }
    }

    /// <summary>Text distinct values retained across batches in one execution.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets ordinal text values indexed by column and nullable grouping key.</summary>
        internal DistinctValues<string>?[]? TextDistinct { get; set; }
    }
}
