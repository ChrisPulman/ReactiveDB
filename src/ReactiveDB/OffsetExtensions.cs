// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Offset window operations over ordered asynchronous rows.</summary>
public static class OffsetExtensions
{
    /// <summary>Extension members for ordered asynchronous rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">Rows in window order.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Returns the Lag value one row away within each partition, or the default value.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key.</param>
        /// <param name="valueSelector">Selects the row value.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lag<TKey, TValue>(Func<T, TKey> partitionBy, Func<T, TValue> valueSelector) =>
            source.Lag(partitionBy, valueSelector, 1, default!);

        /// <summary>Returns each row and the value from an earlier row in its partition. Preserves input order.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key, including null keys.</param>
        /// <param name="valueSelector">Selects the value from a row.</param>
        /// <param name="offset">The nonnegative distance; zero selects the current row.</param>
        /// <param name="defaultValue">The value returned when the offset is outside the partition.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lag<TKey, TValue>(Func<T, TKey> partitionBy, Func<T, TValue> valueSelector, int offset, TValue defaultValue) =>
            source.Lag(partitionBy, valueSelector, offset, defaultValue, CancellationToken.None);

        /// <summary>Returns each row and the value from an earlier row in its partition. Preserves input order.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key, including null keys.</param>
        /// <param name="valueSelector">Selects the value from a row.</param>
        /// <param name="offset">The nonnegative distance.</param>
        /// <param name="defaultValue">The value returned when the offset is outside the partition.</param>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lag<TKey, TValue>(
            Func<T, TKey> partitionBy,
            Func<T, TValue> valueSelector,
            int offset,
            TValue defaultValue,
            CancellationToken cancellationToken) =>
            Create(source, partitionBy, valueSelector, offset, defaultValue, false, cancellationToken);

        /// <summary>Returns the Lead value one row away within each partition, or the default value.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key.</param>
        /// <param name="valueSelector">Selects the row value.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lead<TKey, TValue>(Func<T, TKey> partitionBy, Func<T, TValue> valueSelector) =>
            source.Lead(partitionBy, valueSelector, 1, default!);

        /// <summary>Returns each row and the value from a later row in its partition. Preserves input order.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key, including null keys.</param>
        /// <param name="valueSelector">Selects the value from a row.</param>
        /// <param name="offset">The nonnegative distance; zero selects the current row.</param>
        /// <param name="defaultValue">The value returned when the offset is outside the partition.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lead<TKey, TValue>(Func<T, TKey> partitionBy, Func<T, TValue> valueSelector, int offset, TValue defaultValue) =>
            source.Lead(partitionBy, valueSelector, offset, defaultValue, CancellationToken.None);

        /// <summary>Returns each row and the value from a later row in its partition. Preserves input order.</summary>
        /// <typeparam name="TKey">The partition key type.</typeparam>
        /// <typeparam name="TValue">The selected value type.</typeparam>
        /// <param name="partitionBy">Selects the partition key, including null keys.</param>
        /// <param name="valueSelector">Selects the value from a row.</param>
        /// <param name="offset">The nonnegative distance.</param>
        /// <param name="defaultValue">The value returned when the offset is outside the partition.</param>
        /// <param name="cancellationToken">Cancels enumeration.</param>
        /// <returns>Rows paired with their offset values.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<(T Row, TValue Value)> Lead<TKey, TValue>(
            Func<T, TKey> partitionBy,
            Func<T, TValue> valueSelector,
            int offset,
            TValue defaultValue,
            CancellationToken cancellationToken) =>
            Create(source, partitionBy, valueSelector, offset, defaultValue, true, cancellationToken);
    }

    /// <summary>Validates and creates an offset operation.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="source">The rows.</param>
    /// <param name="partitionBy">The partition selector.</param>
    /// <param name="valueSelector">The value selector.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="defaultValue">The fallback value.</param>
    /// <param name="lead">Whether to look forward.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The offset rows.</returns>
    private static IAsyncEnumerable<(T Row, TValue Value)> Create<T, TKey, TValue>(
        IAsyncEnumerable<T> source,
        Func<T, TKey> partitionBy,
        Func<T, TValue> valueSelector,
        int offset,
        TValue defaultValue,
        bool lead,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(partitionBy);
        ArgumentNullException.ThrowIfNull(valueSelector);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        return lead
            ? Forward(source, partitionBy, valueSelector, offset, defaultValue, cancellationToken)
            : Backward(source, partitionBy, valueSelector, offset, defaultValue, cancellationToken);
    }

    /// <summary>Retains at most the requested lag per partition.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <typeparam name="TKey">Partition type.</typeparam>
    /// <typeparam name="TValue">Projected value type.</typeparam>
    /// <param name="source">Ordered input.</param>
    /// <param name="partitionBy">Partition selector.</param>
    /// <param name="valueSelector">Offset value selector.</param>
    /// <param name="offset">Distance behind the current row.</param>
    /// <param name="defaultValue">Fallback for an insufficient history.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Rows paired with preceding values.</returns>
    private static async IAsyncEnumerable<(T Row, TValue Value)> Backward<T, TKey, TValue>(
        IAsyncEnumerable<T> source,
        Func<T, TKey> partitionBy,
        Func<T, TValue> valueSelector,
        int offset,
        TValue defaultValue,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var history = new Dictionary<Key<TKey>, Queue<TValue>>();
        await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = valueSelector(row);
            if (offset == 0)
            {
                yield return (row, value);
                continue;
            }

            var key = new Key<TKey>(partitionBy(row));
            ref var queue = ref CollectionsMarshal.GetValueRefOrAddDefault(history, key, out _);
            queue ??= new();
            var previous = queue.Count == offset ? queue.Dequeue() : defaultValue;
            queue.Enqueue(value);
            yield return (row, previous);
        }
    }

    /// <summary>Buffers partitions and emits values in source order.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="source">The rows.</param>
    /// <param name="partitionBy">The partition selector.</param>
    /// <param name="valueSelector">The value selector.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="defaultValue">The fallback value.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The offset rows.</returns>
    private static async IAsyncEnumerable<(T Row, TValue Value)> Forward<T, TKey, TValue>(
        IAsyncEnumerable<T> source,
        Func<T, TKey> partitionBy,
        Func<T, TValue> valueSelector,
        int offset,
        TValue defaultValue,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var partitions = new Dictionary<Key<TKey>, List<TValue>>();
        var rows = new List<(T Row, List<TValue> Values, int Index)>();
        await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = new Key<TKey>(partitionBy(row));
            var values = GetPartition(partitions, key);

            rows.Add((row, values, values.Count));
            values.Add(valueSelector(row));
        }

        foreach (var (row, values, index) in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = (long)index + offset;
            yield return (row, target < values.Count ? values[(int)target] : defaultValue);
        }
    }

    /// <summary>Gets or creates a partition.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="partitions">The partition map.</param>
    /// <param name="key">The partition key.</param>
    /// <returns>The partition values.</returns>
    private static List<TValue> GetPartition<TKey, TValue>(Dictionary<Key<TKey>, List<TValue>> partitions, Key<TKey> key)
    {
        ref var values = ref CollectionsMarshal.GetValueRefOrAddDefault(partitions, key, out _);
        return values ??= [];
    }

    /// <summary>A non-null wrapper allowing null partition keys.</summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <param name="Value">The partition key.</param>
    private readonly record struct Key<TKey>(TKey Value);
}
