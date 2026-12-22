// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Seeks explicit SQLite secondary indexes in physical key order.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Streams records whose declared index columns begin with a nonempty key.</summary>
    /// <param name="indexName">Explicit catalog index name.</param>
    /// <param name="key">Leading fields in SQLite storage classes.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical fields including any appended row locator.</returns>
    /// <exception cref="ArgumentException">The key is empty or invalid.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> SeekIndexAsync(string indexName, IReadOnlyList<object?> key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        var prefix = SqliteSeekBounds.Copy(key);
        if (prefix.Length == 0)
        {
            throw new ArgumentException("A SQLite seek requires a key.", nameof(key));
        }

        return ReadBoundedIndexAsync(indexName, prefix, prefix, cancellationToken);
    }

    /// <summary>Streams records between inclusive index prefixes in declaration order.</summary>
    /// <param name="indexName">Explicit catalog index name.</param>
    /// <param name="lower">First prefix or an empty list for the beginning.</param>
    /// <param name="upper">Last prefix or an empty list for the end.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical fields including any appended row locator.</returns>
    public IAsyncEnumerable<IReadOnlyList<object?>> ReadIndexRangeAsync(
        string indexName,
        IReadOnlyList<object?> lower,
        IReadOnlyList<object?> upper,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        return ReadBoundedIndexAsync(indexName, SqliteSeekBounds.Copy(lower), SqliteSeekBounds.Copy(upper), cancellationToken);
    }

    /// <summary>Resolves the index and stops traversal at the first excluded record.</summary>
    /// <param name="name">Catalog name.</param>
    /// <param name="lower">Detached lower bound.</param>
    /// <param name="upper">Detached upper bound.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Matching physical records.</returns>
    private async IAsyncEnumerable<IReadOnlyList<object?>> ReadBoundedIndexAsync(
        string name,
        object?[] lower,
        object?[] upper,
        [EnumeratorCancellation] CancellationToken token)
    {
        var entry = await FindSeekIndexAsync(name, token).ConfigureAwait(false);
        var info = await DescribeTableAsync(entry.TableName, token).ConfigureAwait(false);
        var terms = SqliteSeekLayout.Parse(entry, info);
        if (_legacyIndexOrder)
        {
            for (var i = 0; i < terms.Length; i++)
            {
                terms[i].Descending = false;
            }
        }

        var bounds = new SqliteSeekBounds(terms, _encoding, lower, upper);
        var seek = lower.Length == 0 ? null : bounds;
        await foreach (var row in ReadIndexPagesAsync(entry.RootPage, token, seek).ConfigureAwait(false))
        {
            if (bounds.Order(row, upper) > 0)
            {
                yield break;
            }

            yield return row;
        }
    }

    /// <summary>Finds an unambiguous secondary index definition.</summary>
    /// <param name="name">Index name.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The matching catalog entry.</returns>
    /// <exception cref="InvalidDataException">Duplicate index names exist.</exception>
    /// <exception cref="ArgumentException">The index does not exist.</exception>
    private async ValueTask<SqliteSchemaEntry> FindSeekIndexAsync(string name, CancellationToken token)
    {
        SqliteSchemaEntry? match = null;
        var cursor = ReadSchemaAsync(token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var entry = cursor.Current;
                if (entry.Type != "index" || !string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (match is not null)
                {
                    throw new InvalidDataException("Duplicate SQLite index name.");
                }

                match = entry;
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return match ?? throw new ArgumentException("SQLite index was not found.", nameof(name));
    }

    /// <summary>Locates the earliest candidate on a leaf or interior page.</summary>
    /// <param name="page">Validated page.</param>
    /// <param name="count">Cell count.</param>
    /// <param name="bounds">Index comparator and prefixes.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>First matching or greater slot, or the rightmost child position.</returns>
    private async ValueTask<int> SeekSlotAsync(byte[] page, int count, SqliteSeekBounds bounds, CancellationToken token)
    {
        var interior = page[0] == IndexInterior;
        var header = interior ? InteriorHeaderBytes : LeafHeaderBytes;
        var prefix = interior ? sizeof(uint) : 0;
        var probes = new HashSet<uint>();
        var start = 0;
        while (start < count)
        {
            var middle = start + ((count - start) >> 1);
            var offset = IndexOffset(page, header, middle) + prefix;

            // A probe may later be emitted. Track its overflow chain independently.
            probes.Clear();
            var row = await ReadIndexCellAsync(page, offset, probes, token).ConfigureAwait(false);
            if (bounds.Order(row, bounds.Lower) < 0)
            {
                start = middle + 1;
            }
            else
            {
                count = middle;
            }
        }

        return start;
    }
}
