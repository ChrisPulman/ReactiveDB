// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams individual list elements with their source row and one-based position.</summary>
public static class UnnestExtensions
{
    /// <summary>List operations on asynchronous rows.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="source">Input stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Expands nonempty lists in input order, preserving null elements.</summary>
        /// <typeparam name="TValue">Element type.</typeparam>
        /// <param name="selector">List reader evaluated once per row.</param>
        /// <param name="cancellationToken">Subscription cancellation.</param>
        /// <returns>A cold stream with positions restarting at one for each list.</returns>
        public IAsyncEnumerable<(T Row, int Position, TValue Value)> Unnest<TValue>(
            Func<T, IReadOnlyList<TValue>?> selector,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(selector);
            return Expand(source, selector, cancellationToken);
        }
    }

    /// <summary>Enumerates one subscription without buffering or boxing list elements.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <typeparam name="TValue">Element type.</typeparam>
    /// <param name="source">Input stream.</param>
    /// <param name="selector">List accessor.</param>
    /// <param name="token">Subscription cancellation.</param>
    /// <returns>Expanded values.</returns>
    private static async IAsyncEnumerable<(T Row, int Position, TValue Value)> Expand<T, TValue>(
        IAsyncEnumerable<T> source,
        Func<T, IReadOnlyList<TValue>?> selector,
        [EnumeratorCancellation] CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (selector(row) is not { } items)
            {
                continue;
            }

            for (var i = 0; i < items.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                yield return (row, i + 1, items[i]);
            }
        }
    }
}
