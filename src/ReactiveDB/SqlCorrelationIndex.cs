// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Builds a lazy per-enumeration lookup for ordinary correlated equality.</summary>
/// <typeparam name="T">Inner row type.</typeparam>
/// <param name="source">Stable inner relation.</param>
/// <param name="read">Selector for the inner key.</param>
/// <param name="probe">Current outer key.</param>
/// <param name="policy">Late-bound comparison policy requiring the original predicate.</param>
internal sealed class SqlCorrelationIndex<T>(IAsyncEnumerable<T> source, Func<T, object?> read, Func<object?> probe, Func<SqlCollation?> policy) : IAsyncEnumerable<T>
{
    /// <summary>Published only after a complete, uncancelled scan.</summary>
    private Dictionary<object, List<T>>? _index;

    /// <inheritdoc/>
    public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        if (probe() is not { } value)
        {
            yield break;
        }

        if (policy() is not null)
        {
            await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }

            yield break;
        }

        _index ??= await BuildAsync(cancellationToken).ConfigureAwait(false);
        if (!_index.TryGetValue(value, out var matches))
        {
            yield break;
        }

        foreach (var match in matches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return match;
        }
    }

    /// <summary>Stores duplicate matches in source order and excludes null keys.</summary>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Complete index.</returns>
    private async ValueTask<Dictionary<object, List<T>>> BuildAsync(CancellationToken token)
    {
        var index = new Dictionary<object, List<T>>(new SqlJoinKeys([], false));
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (read(row) is { } key)
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(index, key, out _) ??= []).Add(row);
            }
        }

        return index;
    }
}
