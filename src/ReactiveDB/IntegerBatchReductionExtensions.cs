// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Single-pass reductions of integer column batches.</summary>
public static class IntegerBatchReductionExtensions
{
    /// <summary>Provides reductions on asynchronous integer batches.</summary>
    /// <param name="source">Integer column batches.</param>
    extension(IAsyncEnumerable<ReadOnlyMemory<int>> source)
    {
        /// <summary>Computes an exact wide sum, count, minimum and maximum in one pass.</summary>
        /// <param name="cancellationToken">Cancellation for enumeration and batch processing.</param>
        /// <returns>The reduction; empty input has zero count and sum and null extrema.</returns>
        public async ValueTask<IntegerBatchReduction> ReduceIntegersAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            Int128 sum = 0;
            long count = 0;
            var minimum = int.MaxValue;
            var maximum = int.MinValue;
            cancellationToken.ThrowIfCancellationRequested();
            var enumerator = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = enumerator.ConfigureAwait(false);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                var batch = enumerator.Current.Span.ReduceBatch(cancellationToken);
                sum += batch.Sum;
                count = checked(count + batch.Count);
                minimum = Math.Min(minimum, batch.Minimum ?? int.MaxValue);
                maximum = Math.Max(maximum, batch.Maximum ?? int.MinValue);
            }

            return new(sum, count, count == 0 ? null : minimum, count == 0 ? null : maximum);
        }
    }

    /// <summary>Provides allocation-free contiguous reductions.</summary>
    /// <param name="values">Input values.</param>
    extension(ReadOnlySpan<int> values)
    {
        /// <summary>Reduces contiguous all-valid values without allocating.</summary>
        /// <param name="cancellationToken">Processing cancellation.</param>
        /// <returns>Materialized statistics.</returns>
        internal IntegerBatchReduction ReduceBatch(CancellationToken cancellationToken)
        {
            var minimum = int.MaxValue;
            var maximum = int.MinValue;
            var offset = 0;
            var lowSum = Vector<long>.Zero;
            var highSum = Vector<long>.Zero;
            var minima = new Vector<int>(minimum);
            var maxima = new Vector<int>(maximum);
            long partial = 0;
            for (; offset <= values.Length - Vector<int>.Count; offset += Vector<int>.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vector = new Vector<int>(values.Slice(offset));
                Vector.Widen(vector, out Vector<long> low, out Vector<long> high);
                lowSum += low;
                highSum += high;
                minima = Vector.Min(minima, vector);
                maxima = Vector.Max(maxima, vector);
            }

            if (offset > 0)
            {
                partial = Vector.Sum(lowSum) + Vector.Sum(highSum);
                for (var lane = 0; lane < Vector<int>.Count; lane++)
                {
                    minimum = Math.Min(minimum, minima[lane]);
                    maximum = Math.Max(maximum, maxima[lane]);
                }
            }

            for (; offset < values.Length; offset++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var value = values[offset];
                partial += value;
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }

            return new(partial, values.Length, values.IsEmpty ? null : minimum, values.IsEmpty ? null : maximum);
        }
    }
}
