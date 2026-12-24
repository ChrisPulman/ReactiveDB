// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Builds one ordered search index per partition and enumeration.</summary>
/// <typeparam name="TKey">Partition key type.</typeparam>
/// <typeparam name="TOrder">Order value type.</typeparam>
/// <typeparam name="TRight">Indexed row type.</typeparam>
/// <param name="match">Requested inequality.</param>
/// <param name="comparers">Partition and order semantics.</param>
/// <param name="preserve">Whether to retain unmatched right rows.</param>
internal sealed class AsOfLookup<TKey, TOrder, TRight>(
    AsOfMatch match,
    (IEqualityComparer<TKey>? Partition, IComparer<TOrder>? Order) comparers,
    bool preserve)
    where TKey : notnull
{
    /// <summary>Whether to order each partition from greatest to least.</summary>
    private readonly bool _descending = match is AsOfMatch.AtOrBefore or AsOfMatch.Before;

    /// <summary>Whether an equal order value must be skipped.</summary>
    private readonly bool _strict = match is AsOfMatch.Before or AsOfMatch.After;

    /// <summary>Comparison for non-null values.</summary>
    private readonly IComparer<TOrder> _order = comparers.Order ?? Comparer<TOrder>.Default;

    /// <summary>Streams probes after building the right index.</summary>
    /// <typeparam name="TLeft">Probe type.</typeparam>
    /// <typeparam name="TResult">Output type.</typeparam>
    /// <param name="left">Probe input.</param>
    /// <param name="right">Indexed input.</param>
    /// <param name="leftKey">Probe key.</param>
    /// <param name="rightKey">Indexed key.</param>
    /// <param name="project">Output projections.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Matched and requested unmatched rows.</returns>
    internal async IAsyncEnumerable<TResult> Join<TLeft, TResult>(
        IAsyncEnumerable<TLeft> left,
        IAsyncEnumerable<TRight> right,
        Func<TLeft, (TKey Partition, TOrder Order)> leftKey,
        Func<TRight, (TKey Partition, TOrder Order)> rightKey,
        (Func<TLeft, TRight, TResult> Both, Func<TLeft, TResult>? Left, Func<TRight, TResult>? Right) project,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var retained = preserve ? new List<TRight>() : null;
        var index = await BuildAsync(right, rightKey, retained, token).ConfigureAwait(false);
        var seen = retained is null ? null : new bool[retained.Count];
        await using (var probe = left.GetAsyncEnumerator(token))
        {
            while (await probe.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var row = probe.Current;
                if (Find(index, leftKey(row), token) is { } hit)
                {
                    if (seen is not null)
                    {
                        seen[hit.Position] = true;
                    }

                    yield return project.Both(row, hit.Row);
                }
                else if (project.Left is not null)
                {
                    yield return project.Left(row);
                }
            }
        }

        if (seen is not null)
        {
            var position = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var offset = seen.AsSpan(position).IndexOf(false);
                if (offset < 0)
                {
                    yield break;
                }

                position += offset;
                yield return project.Right!(retained![position]);
                position++;
            }
        }
    }

    /// <summary>Handles monotone partitions in linear time, preserving input order for ties.</summary>
    /// <param name="bucket">Non-empty partition.</param>
    /// <param name="compare">Stable comparison in search order.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <exception cref="OperationCanceledException">The scan was cancelled.</exception>
    private static void OrderBucket(List<Entry> bucket, Comparison<Entry> compare, CancellationToken token)
    {
        if (bucket.Count == 1)
        {
            return;
        }

        var reverse = compare(bucket[0], bucket[1]) > 0;
        const int firstUnchecked = 2;
        for (var index = firstUnchecked; index < bucket.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            if ((compare(bucket[index - 1], bucket[index]) > 0) == reverse)
            {
                continue;
            }

            try
            {
                bucket.Sort((first, second) =>
                {
                    token.ThrowIfCancellationRequested();
                    return compare(first, second);
                });
            }
            catch (InvalidOperationException) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }

            return;
        }

        if (reverse)
        {
            bucket.Reverse();
        }
    }

    /// <summary>Compares values in nearest-first search order.</summary>
    /// <param name="first">First value.</param>
    /// <param name="second">Second value.</param>
    /// <returns>Ordering sign.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Compare(TOrder first, TOrder second) => _descending ? _order.Compare(second, first) : _order.Compare(first, second);

    /// <summary>Breaks equal order values by input position.</summary>
    /// <param name="x">First entry.</param>
    /// <param name="y">Second entry.</param>
    /// <returns>Stable order.</returns>
    private int CompareEntries(Entry x, Entry y)
    {
        var order = Compare(x.Order, y.Order);
        return order == 0 ? x.Position.CompareTo(y.Position) : order;
    }

    /// <summary>Indexes non-null values and orders each partition.</summary>
    /// <param name="rows">Right stream.</param>
    /// <param name="selector">Right key projection.</param>
    /// <param name="retained">Original input if unmatched rows are requested.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Completed partitions.</returns>
    private async ValueTask<Dictionary<TKey, List<Entry>>> BuildAsync(
        IAsyncEnumerable<TRight> rows,
        Func<TRight, (TKey Partition, TOrder Order)> selector,
        List<TRight>? retained,
        CancellationToken token)
    {
        var index = new Dictionary<TKey, List<Entry>>(comparers.Partition);
        var limits = SqlStatementLimits.Active;
        var position = 0;
        await using var cursor = rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            var (partition, order) = selector(row);
            if (retained is null && (partition is null || order is null))
            {
                continue;
            }

            limits.CheckBuffer(position + 1L);
            retained?.Add(row);
            if (partition is not null && order is not null)
            {
                var bucket = CollectionsMarshal.GetValueRefOrAddDefault(index, partition, out _) ??= [];
                bucket.Add(new(order, row, position));
            }

            position++;
        }

        Comparison<Entry> compare = CompareEntries;
        foreach (var bucket in index.Values)
        {
            token.ThrowIfCancellationRequested();
            OrderBucket(bucket, compare, token);
            token.ThrowIfCancellationRequested();
        }

        token.ThrowIfCancellationRequested();
        return index;
    }

    /// <summary>Locates the first entry satisfying the inequality in sorted order.</summary>
    /// <param name="index">Partition index.</param>
    /// <param name="key">Probe partition and value.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Nearest eligible entry, if present.</returns>
    private Entry? Find(Dictionary<TKey, List<Entry>> index, (TKey Partition, TOrder Order) key, CancellationToken token)
    {
        if (key.Partition is null || key.Order is null || !index.TryGetValue(key.Partition, out var bucket))
        {
            return null;
        }

        var low = 0;
        var high = bucket.Count;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            var comparison = Compare(bucket[middle].Order, key.Order);
            token.ThrowIfCancellationRequested();
            if (comparison < 0 || (_strict && comparison == 0))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low == bucket.Count ? null : bucket[low];
    }

    /// <summary>Ordered right value and original position.</summary>
    /// <param name="Order">Non-null order value.</param>
    /// <param name="Row">Right row.</param>
    /// <param name="Position">Original ordinal.</param>
    private readonly record struct Entry(TOrder Order, TRight Row, int Position);
}
