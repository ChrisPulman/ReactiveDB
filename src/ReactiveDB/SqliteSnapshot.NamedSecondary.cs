// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Retrieves complete logical rows through secondary index locators.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Streams the owning table rows matching a nonempty secondary key prefix.</summary>
    /// <param name="indexName">Explicit or automatic index name.</param>
    /// <param name="key">Leading indexed fields in SQLite storage classes.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Independent named rows in index order, retaining duplicate keys.</returns>
    /// <exception cref="ArgumentException">The name or prefix is invalid.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SeekNamedIndexAsync(
        string indexName,
        IReadOnlyList<object?> key,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        var prefix = CopyPrefix(key);
        return ReadNamedSecondaryAsync(indexName, prefix, prefix, cancellationToken);
    }

    /// <summary>Streams complete table rows between two inclusive secondary key prefixes.</summary>
    /// <param name="indexName">Explicit or automatic index name.</param>
    /// <param name="lower">First prefix in index order, or empty for the beginning.</param>
    /// <param name="upper">Last prefix in index order, or empty for the end.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Named table rows in secondary key order.</returns>
    /// <exception cref="ArgumentException">The name or bounds are invalid.</exception>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedIndexRangeAsync(
        string indexName,
        IReadOnlyList<object?> lower,
        IReadOnlyList<object?> upper,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        return ReadNamedSecondaryAsync(indexName, SqliteSeekBounds.Copy(lower), SqliteSeekBounds.Copy(upper), cancellationToken);
    }

    /// <summary>Binds both trees once and follows only qualifying locators.</summary>
    /// <param name="name">Index name.</param>
    /// <param name="lower">Detached lower bound.</param>
    /// <param name="upper">Detached upper bound.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Selected named rows.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedSecondaryAsync(
        string name,
        object?[] lower,
        object?[] upper,
        [EnumeratorCancellation] CancellationToken token)
    {
        var index = await ResolveIndexAsync(name, token).ConfigureAwait(false);
        var table = await ResolveTableAsync(index.TableName, token).ConfigureAwait(false);
        var functions = CaptureFunctions(token);
        var lookup = SqliteAutoIndex.Lookup(index, table, functions);
        var collations = Volatile.Read(ref _collations);
        var bounds = CreateSeekBounds(lookup.Terms, lower, upper, collations);
        var readers = SqliteGeneratedPlan.Bind(lookup.Info, functions);
        var primary = lookup.Info.WithoutRowId ? CreateSeekBounds(lookup.Primary, lookup.Key, lookup.Key, collations) : null;
        var seek = lower.Length == 0 ? null : bounds;
        await foreach (var record in ReadIndexPagesAsync(index.RootPage, token, seek).ConfigureAwait(false))
        {
            if (bounds.Order(record, upper) > 0)
            {
                yield break;
            }

            var id = lookup.Locate(record);
            var row = await FollowLocatorAsync(table.RootPage, id, primary, token).ConfigureAwait(false);
            var values = ProjectNamedRow(lookup.Info, readers, row);
            lookup.Validate(record, row, values, bounds);
            yield return values;
        }
    }

    /// <summary>Seeks the exact table record without reopening the catalog.</summary>
    /// <param name="root">Owning table root.</param>
    /// <param name="id">Signed row identifier for rowid tables.</param>
    /// <param name="primary">Complete primary key for WITHOUT ROWID tables.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The referenced table record.</returns>
    /// <exception cref="InvalidDataException">The locator is dangling.</exception>
    private async ValueTask<SqliteLogicalRow> FollowLocatorAsync(uint root, long id, SqliteSeekBounds? primary, CancellationToken token)
    {
        if (primary is null)
        {
            await using var rows = ReadTreeAsync(root, token, new(id, id)).GetAsyncEnumerator(token);
            if (await rows.MoveNextAsync().ConfigureAwait(false))
            {
                return new(id, rows.Current.Values);
            }
        }
        else
        {
            await using var keys = ReadIndexPagesAsync(root, token, primary).GetAsyncEnumerator(token);
            if (await keys.MoveNextAsync().ConfigureAwait(false) && primary.Order(keys.Current, primary.Lower) == 0)
            {
                return new(0, keys.Current);
            }
        }

        throw new InvalidDataException("SQLite secondary index points to a missing table row.");
    }
}
