// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Aggregates a typed input stream into sparse rows of named or numeric cells.</summary>
public static class PivotExtensions
{
    /// <summary>Reshaping operations for asynchronous rows.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="source">Input stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Groups rows and accumulates only the categories present in each group.</summary>
        /// <typeparam name="TKey">Row identifier.</typeparam>
        /// <typeparam name="TColumn">Column identifier.</typeparam>
        /// <typeparam name="TState">Accumulator type.</typeparam>
        /// <param name="rowKey">Selects the retained row key.</param>
        /// <param name="columnKey">Selects the category.</param>
        /// <param name="seed">Creates the initial state for one occupied cell.</param>
        /// <param name="add">Updates the cell with the input row.</param>
        /// <param name="cancellationToken">Cancellation for each scan.</param>
        /// <returns>One sparse row per group in first-seen order.</returns>
        public IAsyncEnumerable<(TKey Key, IReadOnlyDictionary<TColumn, TState> Cells)> Pivot<TKey, TColumn, TState>(
            Func<T, TKey> rowKey,
            Func<T, TColumn> columnKey,
            Func<TState> seed,
            Func<TState, T, TState> add,
            CancellationToken cancellationToken)
            where TKey : notnull
            where TColumn : notnull
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(rowKey);
            ArgumentNullException.ThrowIfNull(columnKey);
            ArgumentNullException.ThrowIfNull(seed);
            ArgumentNullException.ThrowIfNull(add);
            return Scan(source, rowKey, columnKey, seed, add, cancellationToken);
        }
    }

    /// <summary>Builds independent dictionaries for each subscription.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <typeparam name="TKey">Row key.</typeparam>
    /// <typeparam name="TColumn">Column key.</typeparam>
    /// <typeparam name="TState">Accumulator state.</typeparam>
    /// <param name="source">Input stream.</param>
    /// <param name="rowKey">Row selector.</param>
    /// <param name="columnKey">Column selector.</param>
    /// <param name="seed">Cell factory.</param>
    /// <param name="add">Cell update.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Aggregated rows.</returns>
    private static async IAsyncEnumerable<(TKey Key, IReadOnlyDictionary<TColumn, TState> Cells)> Scan<T, TKey, TColumn, TState>(
        IAsyncEnumerable<T> source,
        Func<T, TKey> rowKey,
        Func<T, TColumn> columnKey,
        Func<TState> seed,
        Func<TState, T, TState> add,
        [EnumeratorCancellation] CancellationToken token)
        where TKey : notnull
        where TColumn : notnull
    {
        var groups = new Dictionary<TKey, Dictionary<TColumn, TState>>();
        await using (var cursor = source.GetAsyncEnumerator(token))
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var item = cursor.Current;
                var cells = CollectionsMarshal.GetValueRefOrAddDefault(groups, rowKey(item), out _) ??= [];
                ref var value = ref CollectionsMarshal.GetValueRefOrAddDefault(cells, columnKey(item), out var found);
                value = add(found ? value! : seed(), item);
            }
        }

        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            yield return (group.Key, group.Value);
        }
    }
}
