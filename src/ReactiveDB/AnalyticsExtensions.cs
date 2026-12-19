// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Analytical operators over asynchronous rows.</summary>
public static class AnalyticsExtensions
{
    /// <summary>Estimates numeric order statistics from bounded samples.</summary>
    /// <typeparam name="T">Numeric observation type.</typeparam>
    /// <param name="source">Observation stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
        where T : struct, System.Numerics.INumber<T>
    {
        /// <summary>Estimates a quantile using a bounded digest of finite numeric observations.</summary>
        /// <param name="fraction">Probability between zero and one.</param>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>Estimated quantile, or null when no finite observations exist.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The fraction is outside the unit interval.</exception>
        public async ValueTask<double?> ApproxQuantileAsync(double fraction, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(fraction));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var digest = new QuantileDigest();
            var any = false;
            await using var cursor = source.GetAsyncEnumerator(cancellationToken);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var value = double.CreateSaturating(cursor.Current);
                if (!double.IsFinite(value))
                {
                    continue;
                }

                digest.Add(value);
                any = true;
            }

            return any ? digest.Quantile(fraction) : null;
        }

        /// <summary>Samples a numeric stream and returns the observation at the requested rank.</summary>
        /// <param name="fraction">Probability between zero and one.</param>
        /// <param name="sampleSize">Maximum retained observations.</param>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>Selected observation, or null for an empty stream.</returns>
        public async ValueTask<T?> ReservoirQuantileAsync(decimal fraction, int sampleSize, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentOutOfRangeException.ThrowIfNegative(fraction);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(fraction, 1M);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleSize);
            cancellationToken.ThrowIfCancellationRequested();
            var sample = await SqlSampling.CollectAsync(source, sampleSize, null, cancellationToken).ConfigureAwait(false);
            if (sample.Count == 0)
            {
                return null;
            }

            sample.Sort();
            return sample[(int)((sample.Count - 1) * fraction)];
        }
    }

    /// <summary>Analyzes source rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">The source rows.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Estimates the most frequent non-null values in a single pass.</summary>
        /// <param name="k">Maximum result size from one through 999,999.</param>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>Ranked values, or null if the stream has no non-null observations.</returns>
        public async ValueTask<IReadOnlyList<T>?> ApproxTopKAsync(int k, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(k, SqlTopK.Limit);
            cancellationToken.ThrowIfCancellationRequested();
            var monitor = new TopK<T>(k, null);
            await using var cursor = source.GetAsyncEnumerator(cancellationToken);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (cursor.Current is { } value)
                {
                    monitor.Add(value);
                }
            }

            return monitor.Result();
        }

        /// <summary>Estimates the number of distinct non-null SQL values.</summary>
        /// <returns>The estimated cardinality.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask<long> ApproxCountDistinctAsync() => source.ApproxCountDistinctAsync(CancellationToken.None);

        /// <summary>Estimates distinct non-null SQL values with bounded memory.</summary>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>The estimated cardinality, or zero for an empty stream.</returns>
        public async ValueTask<long> ApproxCountDistinctAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var sketch = new SqlApproxDistinct();
            await using var cursor = source.GetAsyncEnumerator(cancellationToken);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (cursor.Current is { } value)
                {
                    sketch.Add(value);
                }
            }

            return sketch.Result();
        }

        /// <summary>Aggregates groups in first-key encounter order. Buffers one accumulator per key.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <param name="keySelector">The keySelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<KeyValuePair<TKey, TAccumulate>> AggregateBy<TKey, TAccumulate>(
            Func<T, TKey> keySelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator)
            where TKey : notnull => source.AggregateBy(keySelector, seedFactory, accumulator, null);

        /// <summary>Produces analytical results.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <param name="keySelector">The keySelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <param name="comparer">The comparer.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<KeyValuePair<TKey, TAccumulate>> AggregateBy<TKey, TAccumulate>(
            Func<T, TKey> keySelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            IEqualityComparer<TKey>? comparer)
            where TKey : notnull => source.AggregateBy(keySelector, seedFactory, accumulator, comparer, CancellationToken.None);

        /// <summary>Produces analytical results.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <param name="keySelector">The keySelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <param name="comparer">The comparer.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>The resulting rows.</returns>
        public IAsyncEnumerable<KeyValuePair<TKey, TAccumulate>> AggregateBy<TKey, TAccumulate>(
            Func<T, TKey> keySelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(keySelector);
            ArgumentNullException.ThrowIfNull(seedFactory);
            ArgumentNullException.ThrowIfNull(accumulator);
            return Core(cancellationToken);

            async IAsyncEnumerable<KeyValuePair<TKey, TAccumulate>> Core([EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                var values = new Dictionary<TKey, TAccumulate>(comparer);
                var keys = new List<TKey>();
                await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = keySelector(row);
                    if (!values.TryGetValue(key, out var value))
                    {
                        value = seedFactory(key);
                        keys.Add(key);
                    }

                    values[key] = accumulator(value, row);
                }

                foreach (var key in keys)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return new KeyValuePair<TKey, TAccumulate>(key, values[key]);
                }
            }
        }

        /// <summary>Produces a cumulative value per partition in source order, including the current row.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <typeparam name="TResult">The TResult type.</typeparam>
        /// <param name="partitionSelector">The partitionSelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <param name="resultSelector">The resultSelector.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<TResult> ScanBy<TKey, TAccumulate, TResult>(
            Func<T, TKey> partitionSelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            Func<T, TAccumulate, TResult> resultSelector)
            where TKey : notnull => source.ScanBy(partitionSelector, seedFactory, accumulator, resultSelector, null);

        /// <summary>Produces analytical results.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <typeparam name="TResult">The TResult type.</typeparam>
        /// <param name="partitionSelector">The partitionSelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <param name="resultSelector">The resultSelector.</param>
        /// <param name="comparer">The comparer.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<TResult> ScanBy<TKey, TAccumulate, TResult>(
            Func<T, TKey> partitionSelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            Func<T, TAccumulate, TResult> resultSelector,
            IEqualityComparer<TKey>? comparer)
            where TKey : notnull => source.ScanBy(partitionSelector, seedFactory, accumulator, resultSelector, comparer, CancellationToken.None);

        /// <summary>Produces analytical results.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TAccumulate">The TAccumulate type.</typeparam>
        /// <typeparam name="TResult">The TResult type.</typeparam>
        /// <param name="partitionSelector">The partitionSelector.</param>
        /// <param name="seedFactory">The seedFactory.</param>
        /// <param name="accumulator">The accumulator.</param>
        /// <param name="resultSelector">The resultSelector.</param>
        /// <param name="comparer">The comparer.</param>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>The resulting rows.</returns>
        public IAsyncEnumerable<TResult> ScanBy<TKey, TAccumulate, TResult>(
            Func<T, TKey> partitionSelector,
            Func<TKey, TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            Func<T, TAccumulate, TResult> resultSelector,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(partitionSelector);
            ArgumentNullException.ThrowIfNull(seedFactory);
            ArgumentNullException.ThrowIfNull(accumulator);
            ArgumentNullException.ThrowIfNull(resultSelector);
            return Core(cancellationToken);

            async IAsyncEnumerable<TResult> Core([EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                var values = new Dictionary<TKey, TAccumulate>(comparer);
                await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = partitionSelector(row);
                    var value = values.TryGetValue(key, out var previous) ? previous : seedFactory(key);
                    value = accumulator(value, row);
                    values[key] = value;
                    yield return resultSelector(row, value);
                }
            }
        }

        /// <summary>Assigns one-based row numbers within each partition, in source order.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TResult">The TResult type.</typeparam>
        /// <param name="partitionSelector">The partitionSelector.</param>
        /// <param name="resultSelector">The resultSelector.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<TResult> RowNumberBy<TKey, TResult>(
            Func<T, TKey> partitionSelector,
            Func<T, long, TResult> resultSelector)
            where TKey : notnull => source.RowNumberBy(partitionSelector, resultSelector, null);

        /// <summary>Produces analytical results.</summary>
        /// <typeparam name="TKey">The TKey type.</typeparam>
        /// <typeparam name="TResult">The TResult type.</typeparam>
        /// <param name="partitionSelector">The partitionSelector.</param>
        /// <param name="resultSelector">The resultSelector.</param>
        /// <param name="comparer">The comparer.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<TResult> RowNumberBy<TKey, TResult>(
            Func<T, TKey> partitionSelector,
            Func<T, long, TResult> resultSelector,
            IEqualityComparer<TKey>? comparer)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(resultSelector);
            return source.ScanBy(partitionSelector, static _ => 0L, static (number, _) => checked(number + 1), resultSelector, comparer);
        }
    }
}
