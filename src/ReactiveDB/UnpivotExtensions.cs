// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Expands typed asynchronous rows into named measurements.</summary>
public static class UnpivotExtensions
{
    /// <summary>Reshaping operations for asynchronous rows.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="source">Input stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Emits measurements in selector order, reading each row once.</summary>
        /// <typeparam name="TKey">Retained row identity or grouping fields.</typeparam>
        /// <typeparam name="TValue">Measurement type.</typeparam>
        /// <param name="keySelector">Selects the retained fields once per row.</param>
        /// <param name="columns">Named measurements, copied at binding time.</param>
        /// <param name="includeNulls">Whether to emit null measurements.</param>
        /// <param name="cancellationToken">Subscription cancellation.</param>
        /// <returns>A cold stream of named values.</returns>
        public IAsyncEnumerable<(TKey Key, string Name, TValue Value)> Unpivot<TKey, TValue>(
            Func<T, TKey> keySelector,
            IReadOnlyList<(string Name, Func<T, TValue> Read)> columns,
            bool includeNulls,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(keySelector);
            ArgumentNullException.ThrowIfNull(columns);
            ArgumentOutOfRangeException.ThrowIfZero(columns.Count);
            (string Name, Func<T, TValue> Read)[] entries = [.. columns];
            foreach (var entry in entries)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);
                ArgumentNullException.ThrowIfNull(entry.Read);
            }

            return Expand(source, keySelector, entries, includeNulls, cancellationToken);
        }
    }

    /// <summary>Executes one subscription.</summary>
    /// <typeparam name="T">Source type.</typeparam>
    /// <typeparam name="TKey">Identity type.</typeparam>
    /// <typeparam name="TValue">Measurement type.</typeparam>
    /// <param name="source">Input.</param>
    /// <param name="keySelector">Retained fields.</param>
    /// <param name="entries">Named accessors.</param>
    /// <param name="includeNulls">Null handling.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Named values.</returns>
    private static async IAsyncEnumerable<(TKey Key, string Name, TValue Value)> Expand<T, TKey, TValue>(
        IAsyncEnumerable<T> source,
        Func<T, TKey> keySelector,
        (string Name, Func<T, TValue> Read)[] entries,
        bool includeNulls,
        [EnumeratorCancellation] CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = cursor.Current;
            var key = keySelector(row);
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                var value = entry.Read(row);
                if (includeNulls || value is not null)
                {
                    yield return (key, entry.Name, value);
                }
            }
        }
    }
}
