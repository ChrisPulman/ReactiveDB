// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Seeks explicit and constraint-backed SQLite indexes in physical key order.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Streams records whose declared index columns begin with a nonempty key.</summary>
    /// <param name="indexName">Catalog index name.</param>
    /// <param name="key">Leading fields in SQLite storage classes.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical fields including any appended row locator.</returns>
    /// <exception cref="ArgumentException">The key is empty or invalid.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> SeekIndexAsync(string indexName, IReadOnlyList<object?> key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        return SeekPrefix(indexName, key, false, cancellationToken);
    }

    /// <summary>Streams records between inclusive index prefixes in declaration order.</summary>
    /// <param name="indexName">Catalog index name.</param>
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
        return ReadBoundedIndexAsync(indexName, SqliteSeekBounds.Copy(lower), SqliteSeekBounds.Copy(upper), false, cancellationToken);
    }

    /// <summary>Seeks a nonempty primary-key prefix directly in a WITHOUT ROWID table.</summary>
    /// <param name="tableName">Catalog table name.</param>
    /// <param name="key">Leading primary fields in physical storage classes.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical records with primary fields first, followed by the remaining stored fields.</returns>
    /// <exception cref="ArgumentException">The table name or key is invalid.</exception>
    /// <exception cref="NotSupportedException">The table uses rowids or an unsupported key collation.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> SeekWithoutRowIdAsync(
        string tableName,
        IReadOnlyList<object?> key,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return SeekPrefix(tableName, key, true, cancellationToken);
    }

    /// <summary>Streams an inclusive primary-key range directly from a WITHOUT ROWID table.</summary>
    /// <param name="tableName">Catalog table name.</param>
    /// <param name="lower">First primary prefix in storage order, or empty for the beginning.</param>
    /// <param name="upper">Last primary prefix in storage order, or empty for the end.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical records in primary-key order.</returns>
    /// <exception cref="ArgumentException">The table name or bounds are invalid.</exception>
    /// <exception cref="NotSupportedException">The table uses rowids or an unsupported key collation.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> ReadWithoutRowIdRangeAsync(
        string tableName,
        IReadOnlyList<object?> lower,
        IReadOnlyList<object?> upper,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ReadBoundedIndexAsync(tableName, SqliteSeekBounds.Copy(lower), SqliteSeekBounds.Copy(upper), true, cancellationToken);
    }

    /// <summary>Validates and copies a nonempty physical key before deferred execution.</summary>
    /// <param name="key">Supplied prefix.</param>
    /// <returns>Detached key components.</returns>
    /// <exception cref="ArgumentException">The key is empty.</exception>
    private static object?[] CopyPrefix(IReadOnlyList<object?> key)
    {
        var prefix = SqliteSeekBounds.Copy(key);
        if (prefix.Length == 0)
        {
            throw new ArgumentException("A SQLite seek requires a key.", nameof(key));
        }

        return prefix;
    }

    /// <summary>Detaches one nonempty key for both endpoints.</summary>
    /// <param name="name">Catalog name.</param>
    /// <param name="key">Leading fields.</param>
    /// <param name="primary">Whether to seek table storage.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Matching physical records.</returns>
    /// <exception cref="ArgumentException">The key is empty.</exception>
    private IAsyncEnumerable<IReadOnlyList<object?>> SeekPrefix(string name, IReadOnlyList<object?> key, bool primary, CancellationToken token)
    {
        var prefix = CopyPrefix(key);
        return ReadBoundedIndexAsync(name, prefix, prefix, primary, token);
    }

    /// <summary>Resolves physical ordering and the corresponding root from the same catalog entry.</summary>
    /// <param name="name">Catalog name.</param>
    /// <param name="primary">Whether to seek table storage.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Root page and physical ordering.</returns>
    private async ValueTask<(uint Root, (string Collation, bool Descending)[] Terms)> SeekTreeAsync(string name, bool primary, CancellationToken token)
    {
        if (primary)
        {
            var storage = await ResolveTableAsync(name, token).ConfigureAwait(false);
            return (storage.RootPage, SqliteAutoIndex.StorageOrder(storage).Terms);
        }

        var entry = await ResolveIndexAsync(name, token).ConfigureAwait(false);
        var table = await ResolveTableAsync(entry.TableName, token).ConfigureAwait(false);
        var terms = entry.Sql is null
            ? SqliteAutoIndex.Resolve(entry, table.Sql)
            : SqliteSeekLayout.Parse(entry, SqliteLogicalRow.Describe(table), functions: CaptureFunctions(token));
        return (entry.RootPage, terms);
    }

    /// <summary>Resolves the index and stops traversal at the first excluded record.</summary>
    /// <param name="name">Catalog name.</param>
    /// <param name="lower">Detached lower bound.</param>
    /// <param name="upper">Detached upper bound.</param>
    /// <param name="primary">Whether to seek table storage.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Matching physical records.</returns>
    /// <exception cref="InvalidDataException">The table declaration is missing.</exception>
    private async IAsyncEnumerable<IReadOnlyList<object?>> ReadBoundedIndexAsync(
        string name,
        object?[] lower,
        object?[] upper,
        bool primary,
        [EnumeratorCancellation] CancellationToken token)
    {
        var (root, terms) = await SeekTreeAsync(name, primary, token).ConfigureAwait(false);
        var bounds = CreateSeekBounds(terms, lower, upper, Volatile.Read(ref _collations));
        var seek = lower.Length == 0 ? null : bounds;
        await foreach (var row in ReadIndexPagesAsync(root, token, seek).ConfigureAwait(false))
        {
            if (bounds.Order(row, upper) > 0)
            {
                yield break;
            }

            yield return row;
        }
    }

    /// <summary>Normalizes physical directions for legacy schema formats before validating bounds.</summary>
    /// <param name="terms">Resolved physical ordering.</param>
    /// <param name="lower">First included prefix.</param>
    /// <param name="upper">Last included prefix.</param>
    /// <param name="collations">Snapshot registrations captured for both trees.</param>
    /// <returns>Validated comparisons for the cursor.</returns>
    private SqliteSeekBounds CreateSeekBounds(
        (string Collation, bool Descending)[] terms,
        object?[] lower,
        object?[] upper,
        IReadOnlyDictionary<string, Comparison<string>> collations)
    {
        if (_legacyIndexOrder)
        {
            for (var i = 0; i < terms.Length; i++)
            {
                terms[i].Descending = false;
            }
        }

        return new(terms, _encoding, lower, upper, collations);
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
