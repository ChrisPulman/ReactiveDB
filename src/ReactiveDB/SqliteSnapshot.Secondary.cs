// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads physical secondary index entries.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Streams physical entries of an explicit or automatic SQLite secondary index in storage order.</summary>
    /// <param name="indexName">Index name, matched without case sensitivity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Stored index fields, including row locators.</returns>
    /// <exception cref="ArgumentException">The name is empty or does not identify an index.</exception>
    /// <exception cref="InvalidDataException">The catalog contains duplicate matching indexes or invalid storage.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> ReadIndexAsync(string indexName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        return ReadSecondaryIndexAsync(indexName, cancellationToken);
    }

    /// <summary>Resolves an index catalog entry and streams its physical tree.</summary>
    /// <param name="indexName">Requested index name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Physical index records.</returns>
    /// <exception cref="ArgumentException">The index was not found.</exception>
    /// <exception cref="InvalidDataException">Matching index entries are duplicated or storage is invalid.</exception>
    private async IAsyncEnumerable<IReadOnlyList<object?>> ReadSecondaryIndexAsync(string indexName, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var root = await ResolveIndexAsync(indexName, cancellationToken).ConfigureAwait(false);
        await foreach (var row in ReadIndexPagesAsync(root, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Resolves a unique secondary index before opening its storage cursor.</summary>
    /// <param name="indexName">Requested index name.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>The root page number.</returns>
    /// <exception cref="ArgumentException">The index was not found.</exception>
    /// <exception cref="InvalidDataException">Matching index entries are duplicated.</exception>
    private async ValueTask<uint> ResolveIndexAsync(string indexName, CancellationToken cancellationToken)
    {
        SqliteSchemaEntry? index = null;
        var cursor = ReadSchemaAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var entry = cursor.Current;
                if (entry.Type != "index" || !string.Equals(entry.Name, indexName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (index is not null)
                {
                    throw new InvalidDataException("SQLite schema contains duplicate index names.");
                }

                index = entry;
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        if (index is null)
        {
            throw new ArgumentException("SQLite index was not found.", nameof(indexName));
        }

        return index.RootPage;
    }
}
