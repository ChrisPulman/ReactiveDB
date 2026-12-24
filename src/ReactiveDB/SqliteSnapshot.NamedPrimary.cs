// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Projects named records directly from primary-key storage.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Streams named rows matching a nonempty primary-key prefix in a WITHOUT ROWID table.</summary>
    /// <param name="tableName">Catalog table name.</param>
    /// <param name="key">Leading primary fields in physical key order, copied before enumeration.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Matching logical rows, including generated columns, in primary order.</returns>
    /// <exception cref="ArgumentException">The table name or key is invalid.</exception>
    /// <exception cref="NotSupportedException">The table uses rowids or unsupported storage semantics.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SeekNamedWithoutRowIdAsync(
        string tableName,
        IReadOnlyList<object?> key,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        var prefix = CopyPrefix(key);
        return ReadNamedPrimaryAsync(tableName, prefix, prefix, cancellationToken);
    }

    /// <summary>Streams named rows between two inclusive primary prefixes in a WITHOUT ROWID table.</summary>
    /// <param name="tableName">Catalog table name.</param>
    /// <param name="lower">First prefix in physical order, or empty for the beginning.</param>
    /// <param name="upper">Last prefix in physical order, or empty for the end.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Logical rows in primary order with fields in declaration order.</returns>
    /// <exception cref="ArgumentException">The table name or bounds are invalid.</exception>
    /// <exception cref="NotSupportedException">The table uses rowids or unsupported storage semantics.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedWithoutRowIdRangeAsync(
        string tableName,
        IReadOnlyList<object?> lower,
        IReadOnlyList<object?> upper,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ReadNamedPrimaryAsync(tableName, SqliteSeekBounds.Copy(lower), SqliteSeekBounds.Copy(upper), cancellationToken);
    }

    /// <summary>Resolves a single table declaration for both search and logical projection.</summary>
    /// <param name="tableName">Table to read.</param>
    /// <param name="lower">Detached lower bound.</param>
    /// <param name="upper">Detached upper bound.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Named rows inside the requested interval.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedPrimaryAsync(
        string tableName,
        object?[] lower,
        object?[] upper,
        [EnumeratorCancellation] CancellationToken token)
    {
        var table = await ResolveTableAsync(tableName, token).ConfigureAwait(false);
        var (info, terms) = SqliteAutoIndex.StorageOrder(table);
        var bounds = CreateSeekBounds(terms, lower, upper, Volatile.Read(ref _collations));
        var readers = SqliteGeneratedPlan.Bind(info, CaptureFunctions(token));
        var seek = lower.Length == 0 ? null : bounds;
        await foreach (var row in ReadIndexPagesAsync(table.RootPage, token, seek).ConfigureAwait(false))
        {
            if (bounds.Order(row, upper) > 0)
            {
                yield break;
            }

            yield return ProjectNamedRow(info, readers, new(0, row));
        }
    }
}
