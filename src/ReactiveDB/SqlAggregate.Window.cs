// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Integer batch eligibility and evaluation for window reductions.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Lowers fixed integer window frames to the batch kernel.</summary>
    internal partial record struct Window
    {
        /// <summary>Gets whether evaluating a partition requires independently growing aggregate state.</summary>
        internal readonly bool SupportsWindowSpill => (_item.Invertible || _item.Operation is "MIN" or "MAX")
            && !_item.BuffersInputs && _item.Terms is null;

        /// <summary>Gets whether the integer rolling kernel can evaluate this aggregate.</summary>
        internal readonly bool SupportsIntegerWindow => SupportsWindowSpill
            && _item.Filter is null && SqlCastReader<T>.TypeOf(_item.Read.Target) == "INTEGER";

        /// <summary>Writes a fixed physical frame using integer values and their validity mask.</summary>
        /// <param name="rows">Rows in partition order.</param>
        /// <param name="results">Projection rows in partition order.</param>
        /// <param name="preceding">Number of preceding rows.</param>
        /// <param name="following">Number of following rows.</param>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Whether every operand used the declared integer representation.</returns>
        internal readonly bool WriteIntegerWindow(List<T> rows, List<Dictionary<string, object?>> results, int preceding, int following, CancellationToken token)
        {
            var values = new int[rows.Count];
            var validity = new ulong[(rows.Count + (IntegerBatch.BitsPerWord - 1L)) / IntegerBatch.BitsPerWord];
            for (var i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                switch (_item.Read(rows[i]))
                {
                    case null:
                        break;
                    case int value:
                    {
                        values[i] = value;
                        validity[i / IntegerBatch.BitsPerWord] |= 1UL << (i % IntegerBatch.BitsPerWord);
                        break;
                    }

                    default:
                        return false;
                }
            }

            var windows = new IntegerWindow[rows.Count];
            ((ReadOnlyMemory<int>)values).WritePartitionWindows(validity, preceding, following, windows, token);
            for (var i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var window = windows[i];
                var sum = (decimal?)window.Sum;
                results[i][Name] = _item.Operation switch
                {
                    CountOperation => (object)(long)window.Count,
                    "SUM" => (object?)sum,
                    AverageOperation => (object?)(sum / window.Count),
                    "MIN" => (object?)window.Minimum,
                    _ => window.Maximum,
                };
            }

            return true;
        }
    }
}
