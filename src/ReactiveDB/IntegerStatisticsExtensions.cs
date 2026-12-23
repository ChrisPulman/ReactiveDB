// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One-pass statistics over borrowed integer columns and selections.</summary>
public static class IntegerStatisticsExtensions
{
    /// <summary>Reductions over paired asynchronous batches.</summary>
    /// <param name="source">Borrowed batches, stable until the next move.</param>
    extension(IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)> source)
    {
        /// <summary>Computes covariance and regression over valid pairs in logical lane order.</summary>
        /// <param name="cancellationToken">Cancels enumeration and batch processing.</param>
        /// <returns>Combined statistics across all batches.</returns>
        /// <exception cref="ArgumentNullException">The source is null.</exception>
        /// <exception cref="OverflowException">The valid count exceeds the signed 64-bit range.</exception>
        public async ValueTask<IntegerRegression> RegressIntegersAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var total = default(IntegerRegression);
            var input = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = input.ConfigureAwait(false);
            while (await input.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pair = input.Current;
                total = total.Merge(pair.X.RegressIntegers(pair.Y, cancellationToken));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return total;
        }
    }

    /// <summary>Reductions over asynchronous batches.</summary>
    /// <param name="source">Borrowed batches, stable until the next move.</param>
    extension(IAsyncEnumerable<IntegerBatch> source)
    {
        /// <summary>Computes exact totals and derived statistics in one pass.</summary>
        /// <param name="cancellationToken">Cancels enumeration and batch processing.</param>
        /// <returns>Combined statistics across all batches.</returns>
        /// <exception cref="ArgumentNullException">The source is null.</exception>
        /// <exception cref="OverflowException">The valid count exceeds the signed 64-bit range.</exception>
        public async ValueTask<IntegerMoments> MeasureIntegersAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var total = default(IntegerMoments);
            var input = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = input.ConfigureAwait(false);
            while (await input.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                total = total.Merge(input.Current.MeasureIntegers(cancellationToken));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return total;
        }
    }

    /// <summary>Reductions over asynchronous batches.</summary>
    /// <param name="source">Borrowed batches, stable until the next move.</param>
    extension(IAsyncEnumerable<ReadOnlyMemory<int>> source)
    {
        /// <summary>Computes exact totals and derived statistics in one pass.</summary>
        /// <param name="cancellationToken">Cancels enumeration and batch processing.</param>
        /// <returns>Combined statistics across all batches.</returns>
        /// <exception cref="ArgumentNullException">The source is null.</exception>
        /// <exception cref="OverflowException">The valid count exceeds the signed 64-bit range.</exception>
        public async ValueTask<IntegerMoments> MeasureIntegersAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var total = default(IntegerMoments);
            var input = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = input.ConfigureAwait(false);
            while (await input.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                total = total.Merge(IntegerStatisticsDense.Measure(input.Current.Span, cancellationToken));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return total;
        }
    }

    /// <summary>Reductions over one batch.</summary>
    /// <param name="x">Observed values or predictors.</param>
    extension(IntegerBatch x)
    {
        /// <summary>Measures all non-null logical lanes, counting repeated selections.</summary>
        /// <param name="cancellationToken">Cancels processing.</param>
        /// <returns>Exact totals with derived mean and dispersion.</returns>
        public IntegerMoments MeasureIntegers(CancellationToken cancellationToken) =>
            x.Validity is null && x.Selection is null
                ? IntegerStatisticsDense.Measure(x.Values.Span, cancellationToken)
                : IntegerStatisticsSparse.Measure(x, cancellationToken);

        /// <summary>Regresses responses on predictors, omitting pairs with either lane null.</summary>
        /// <param name="y">Responses with the same logical count as the predictors.</param>
        /// <param name="cancellationToken">Cancels processing.</param>
        /// <returns>Matched statistics and the response-on-predictor model.</returns>
        /// <exception cref="ArgumentException">The logical counts differ.</exception>
        public IntegerRegression RegressIntegers(IntegerBatch y, CancellationToken cancellationToken)
        {
            if (x.Count != y.Count)
            {
                throw new ArgumentException("Paired batches require equal logical counts.", nameof(y));
            }

            return x.Validity is null && x.Selection is null && y.Validity is null && y.Selection is null
                ? IntegerStatisticsDense.Regress(x.Values.Span, y.Values.Span, cancellationToken)
                : IntegerStatisticsSparse.Regress(x, y, cancellationToken);
        }
    }
}
