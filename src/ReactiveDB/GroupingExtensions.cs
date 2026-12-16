// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Computes independent summaries from a single asynchronous scan.</summary>
public static class GroupingExtensions
{
    /// <summary>Provides grouping set operations.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Input stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Aggregates each specified grouping in declaration order. A null selector requests a grand total even for empty input.</summary>
        /// <typeparam name="TKey">Grouping key. A tuple can contain nullable elements.</typeparam>
        /// <typeparam name="TAccumulate">State kept per distinct key per set.</typeparam>
        /// <param name="selectors">Grouping selectors, copied when the query is created.</param>
        /// <param name="seedFactory">Provides a fresh state for a group.</param>
        /// <param name="accumulator">Updates one group with one row.</param>
        /// <param name="comparer">Optional key equality.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Zero-based set index, key and final state. A grand total uses the default key.</returns>
        public IAsyncEnumerable<(int SetIndex, TKey? Key, TAccumulate Value)> AggregateBySets<TKey, TAccumulate>(
            IReadOnlyList<Func<T, TKey>?> selectors,
            Func<TAccumulate> seedFactory,
            Func<TAccumulate, T, TAccumulate> accumulator,
            IEqualityComparer<TKey>? comparer,
            CancellationToken cancellationToken)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(selectors);
            ArgumentOutOfRangeException.ThrowIfZero(selectors.Count);
            ArgumentNullException.ThrowIfNull(seedFactory);
            ArgumentNullException.ThrowIfNull(accumulator);
            Func<T, TKey>?[] sets = [.. selectors];
            return Scan(source, sets, seedFactory, accumulator, comparer, cancellationToken);
        }
    }

    /// <summary>Creates fresh grouping state for each enumeration.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TAccumulate">State type.</typeparam>
    /// <param name="source">Input rows.</param>
    /// <param name="sets">Grouping selectors.</param>
    /// <param name="seed">Initial state factory.</param>
    /// <param name="add">Accumulator.</param>
    /// <param name="comparer">Key equality.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Completed summaries.</returns>
    private static async IAsyncEnumerable<(int SetIndex, TKey? Key, TAccumulate Value)> Scan<T, TKey, TAccumulate>(
        IAsyncEnumerable<T> source,
        Func<T, TKey>?[] sets,
        Func<TAccumulate> seed,
        Func<TAccumulate, T, TAccumulate> add,
        IEqualityComparer<TKey>? comparer,
        [EnumeratorCancellation] CancellationToken token)
        where TKey : notnull
    {
        var groups = new Dictionary<TKey, TAccumulate>?[sets.Length];
        var totals = new TAccumulate[sets.Length];
        for (var index = 0; index < sets.Length; index++)
        {
            if (sets[index] is null)
            {
                totals[index] = seed();
            }
            else
            {
                var entries = new Dictionary<TKey, TAccumulate>(comparer);
                groups[index] = entries;
            }
        }

        await using (var cursor = source.GetAsyncEnumerator(token))
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                AddRow(cursor.Current);
            }
        }

        for (var index = 0; index < groups.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (groups[index] is not { } entries)
            {
                yield return (index, default, totals[index]);
                continue;
            }

            foreach (var pair in entries)
            {
                token.ThrowIfCancellationRequested();
                yield return (index, pair.Key, pair.Value);
            }
        }

        void AddRow(T row)
        {
            for (var index = 0; index < sets.Length; index++)
            {
                if (sets[index] is not { } select)
                {
                    totals[index] = add(totals[index], row);
                    continue;
                }

                ref var value = ref CollectionsMarshal.GetValueRefOrAddDefault(groups[index]!, select(row), out var exists);
                value = add(exists ? value! : seed(), row);
            }
        }
    }
}
