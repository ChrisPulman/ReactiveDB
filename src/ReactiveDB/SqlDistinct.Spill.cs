// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Executes DISTINCT with a finite statement memory limit.</summary>
internal sealed partial class SqlDistinct<T>
{
    /// <summary>Retains a key if this is its first occurrence.</summary>
    /// <param name="counts">Spillable key storage.</param>
    /// <param name="key">Owned comparison tuple.</param>
    /// <returns>Whether this key was previously unseen.</returns>
    private static bool AddFirst(SqlSpillKeyCounts counts, object?[] key)
    {
        var previous = counts.Get(key);
        if (previous != SqlSpillKeyCounts.Missing)
        {
            return false;
        }

        counts.Set(key, previous, 1);
        return true;
    }

    /// <summary>Streams the first row for each key in encounter or stable SQL order.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="filter">Optional predicate.</param>
    /// <param name="page">Requested result page.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Distinct output rows.</returns>
    private async IAsyncEnumerable<Row> RunBudgeted(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        (int Offset, int Limit, bool WithTies) page,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (page.Limit == 0)
        {
            yield break;
        }

        var resources = SqlStatementLimits.Resources!;
        using var counts = new SqlSpillKeyCounts(resources, KeyComparer(), token);
        var rows = order.Length == 0
            ? UnorderedSpill(source, filter, page, counts)
            : OrderedSpill(source, filter, page, counts, resources);
        await foreach (var row in rows.ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Filters and deduplicates in encounter order, stopping at the page boundary.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="filter">Optional predicate.</param>
    /// <param name="page">Requested result page.</param>
    /// <param name="counts">Retained keys.</param>
    /// <returns>Distinct output rows.</returns>
    private async IAsyncEnumerable<Row> UnorderedSpill(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        (int Offset, int Limit, bool WithTies) page,
        SqlSpillKeyCounts counts)
    {
        var token = counts.Token;
        await foreach (var item in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (Rejected(filter, item))
            {
                continue;
            }

            var output = Cached(item);
            var key = new object?[keys.Length];
            ReadKey(item, output, key);
            if (!AddFirst(counts, key) || Skip(ref page.Offset))
            {
                continue;
            }

            yield return Output(output, item);
            page.Limit--;
            if (page.Limit == 0)
            {
                yield break;
            }
        }
    }

    /// <summary>Sorts candidates before deduplication so the first row is the stable winner.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="filter">Optional predicate.</param>
    /// <param name="page">Requested result page.</param>
    /// <param name="counts">Retained keys.</param>
    /// <param name="resources">Statement account.</param>
    /// <returns>Distinct ordered rows.</returns>
    private async IAsyncEnumerable<Row> OrderedSpill(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        (int Offset, int Limit, bool WithTies) page,
        SqlSpillKeyCounts counts,
        SqlQueryResources resources)
    {
        var token = counts.Token;
        var sorter = new SqlExternalSort(resources, order, int.MaxValue, packed: true);
        object?[] boundary = [];
        await foreach (var entry in sorter.PageAsync(SpillSortInput(source, (filter, token)), 0, int.MaxValue, false, token).ConfigureAwait(false))
        {
            var payload = (object?[])entry.Payload!;
            if (!AddFirst(counts, (object?[])payload[0]!) || Skip(ref page.Offset))
            {
                continue;
            }

            if (page.Limit == 0)
            {
                if (!Peers(boundary, entry.Keys))
                {
                    yield break;
                }

                yield return Output((Row?)payload[2], (T)payload[1]!);
                continue;
            }

            yield return Output((Row?)payload[2], (T)payload[1]!);
            page.Limit--;
            if (page.Limit != 0)
            {
                continue;
            }

            if (!page.WithTies)
            {
                yield break;
            }

            boundary = entry.Keys;
        }
    }

    /// <summary>Prepares ordered candidates with evaluated keys and any cached projection.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="input">Optional predicate and enumeration cancellation.</param>
    /// <returns>Rows ready for stable external sorting.</returns>
    private async IAsyncEnumerable<SqlSortEntry> SpillSortInput(
        IAsyncEnumerable<T> source,
        (Func<T, bool?>? Filter, CancellationToken Token) input)
    {
        var (filter, token) = input;
        long position = 0;
        await foreach (var item in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (Rejected(filter, item))
            {
                continue;
            }

            var output = Cached(item);
            var key = new object?[keys.Length];
            ReadKey(item, output, key);
            var sort = new object?[order.Length];
            for (var index = 0; index < order.Length; index++)
            {
                var name = order[index].Name;
                sort[index] = order[index].Validate(output is not null && output.TryGetValue(name, out var value) ? value : _sort[index](item));
            }

            yield return new(position, sort, new object?[] { key, item, output });
            position++;
        }
    }
}
