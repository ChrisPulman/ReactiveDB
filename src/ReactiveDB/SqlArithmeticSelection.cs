// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Materializes computed predicate inputs and falls back to row evaluation on overflow.</summary>
/// <param name="inputs">Computed instruction and destination slot pairs.</param>
/// <param name="fallback">Original row predicate preserving scalar evaluation order.</param>
internal sealed class SqlArithmeticSelection(List<(int Step, int Slot)> inputs, Func<SqlRecord, bool?> fallback)
{
    /// <summary>Prepares vector inputs or evaluates the original predicate for the selected rows.</summary>
    /// <param name="scan">Current source batch and destination slots.</param>
    /// <param name="batch">Evaluated computed instructions.</param>
    /// <param name="records">Records indexed by physical batch position.</param>
    /// <param name="selection">Selected physical positions, or null for every row.</param>
    /// <param name="destination">Receives positions selected by the fallback.</param>
    /// <param name="token">Evaluation cancellation.</param>
    /// <returns>Minus one when vector inputs are ready; otherwise the fallback selection count.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal int Evaluate(SqlVectorizedScan scan, SqlComputedBatch batch, SqlRecord[] records, ReadOnlyMemory<int>? selection, int[] destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            foreach (var (step, slot) in inputs)
            {
                scan.Materialize(batch, step, slot, selection, token);
            }
        }
        catch (OverflowException)
        {
            return EvaluateRows(scan.Count, records, selection, destination, token);
        }

        return -1;
    }

    /// <summary>Evaluates the complete original predicate in selected row order.</summary>
    /// <param name="count">Number of physical rows in the batch.</param>
    /// <param name="records">Records indexed by physical position.</param>
    /// <param name="selection">Selected positions, or null for every row.</param>
    /// <param name="destination">Receives matching positions.</param>
    /// <param name="token">Evaluation cancellation.</param>
    /// <returns>Number of matching rows.</returns>
    private int EvaluateRows(int count, SqlRecord[] records, ReadOnlyMemory<int>? selection, int[] destination, CancellationToken token)
    {
        var selected = selection.GetValueOrDefault().Span;
        var length = selection.HasValue ? selected.Length : count;
        var written = 0;
        for (var index = 0; index < length; index++)
        {
            token.ThrowIfCancellationRequested();
            var physical = selection.HasValue ? selected[index] : index;
            if (fallback(records[physical]) != true)
            {
                continue;
            }

            destination[written] = physical;
            written++;
        }

        return written;
    }
}
