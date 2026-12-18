// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reductions over borrowed nullable integer batches.</summary>
public static class NullableIntegerBatchReductionExtensions
{
    /// <summary>Provides typed integer reductions.</summary>
    /// <param name="source">Borrowed batches.</param>
    extension(IAsyncEnumerable<IntegerBatch> source)
    {
        /// <summary>Reduces valid logical lanes, counting repeated selected indices.</summary>
        /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
        /// <returns>Exact statistics, with null extrema when no valid lanes exist.</returns>
        public async ValueTask<IntegerBatchReduction> ReduceIntegersAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            Int128 sum = 0;
            long count = 0;
            var minimum = int.MaxValue;
            var maximum = int.MinValue;
            var enumerator = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = enumerator.ConfigureAwait(false);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var reduction = enumerator.Current.ReduceBatch(cancellationToken);
                sum += reduction.Sum;
                count = checked(count + reduction.Count);
                minimum = Math.Min(minimum, reduction.Minimum ?? int.MaxValue);
                maximum = Math.Max(maximum, reduction.Maximum ?? int.MinValue);
            }

            return new(sum, count, count == 0 ? null : minimum, count == 0 ? null : maximum);
        }
    }

    /// <summary>Provides reductions over an individual borrowed batch.</summary>
    /// <param name="batch">Borrowed values and lane metadata.</param>
    extension(IntegerBatch batch)
    {
        /// <summary>Reduces physical or selected valid lanes.</summary>
        /// <param name="cancellationToken">Processing cancellation.</param>
        /// <returns>Materialized statistics.</returns>
        internal IntegerBatchReduction ReduceBatch(CancellationToken cancellationToken)
        {
            if (batch.Validity is null && batch.Selection is null)
            {
                return batch.Values.Span.ReduceBatch(cancellationToken);
            }

            Int128 sum = 0;
            long count = 0;
            var minimum = int.MaxValue;
            var maximum = int.MinValue;
            for (var lane = 0; lane < batch.Count; lane++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var index = batch.Selection is { } indices ? indices.Span[lane] : lane;
                ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(batch));
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, batch.Values.Length, nameof(batch));
                if (batch.Validity is { } mask && (mask.Span[index / IntegerBatch.BitsPerWord] & (1UL << (index % IntegerBatch.BitsPerWord))) == 0)
                {
                    continue;
                }

                var value = batch.Values.Span[index];
                sum += value;
                count = checked(count + 1);
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }

            return new(sum, count, count == 0 ? null : minimum, count == 0 ? null : maximum);
        }
    }
}
