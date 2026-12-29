// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Paged;

/// <summary>An immutable generation of a key-ordered column file. Keep the owner open while reading.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, Count = {Count}")]
public sealed class PagedSnapshot
{
    /// <summary>Shared cache of immutable pages.</summary>
    private readonly PageCache _cache;

    /// <summary>Initializes a new instance of the <see cref="PagedSnapshot"/> class.</summary>
    /// <param name="cache">Owner's page pool.</param>
    /// <param name="manifest">Published data boundary.</param>
    internal PagedSnapshot(PageCache cache, PageManifest manifest)
    {
        _cache = cache;
        Manifest = manifest;
    }

    /// <summary>Gets the committed version.</summary>
    public long Version => Manifest.Version;

    /// <summary>Gets the row count.</summary>
    public long Count => Manifest.Count;

    /// <summary>Gets the number of signed 64-bit columns including the key.</summary>
    public int Columns => Manifest.Columns;

    /// <summary>Gets the persisted page range.</summary>
    internal PageManifest Manifest { get; }

    /// <summary>Seeks the ordered primary index, then searches only the matching key vector.</summary>
    /// <param name="key">First-column value.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>An independent row or null if absent.</returns>
    public async ValueTask<long[]?> FindAsync(long key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long low = PageManifest.First;
        var high = Manifest.End;
        while (low < high)
        {
            var middle = low + ((high - low) >> 1);
            var page = await ReadAsync(middle, token).ConfigureAwait(false);
            var keys = ColumnPage.Values(page.Span, 0);
            if (key < keys[0])
            {
                high = middle;
            }
            else if (key > keys[^1])
            {
                low = middle + 1;
            }
            else
            {
                var index = keys.BinarySearch(key);
                return index < 0 ? null : Row(page.Span, index);
            }
        }

        return null;
    }

    /// <summary>Streams rows in ascending key order without materializing the table.</summary>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Independent rows.</returns>
    public async IAsyncEnumerable<long[]> ScanAsync([EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        for (long number = PageManifest.First; number < Manifest.End; number++)
        {
            var page = await ReadAsync(number, token).ConfigureAwait(false);
            var length = ColumnPage.Values(page.Span, 0).Length;
            for (var index = 0; index < length; index++)
            {
                token.ThrowIfCancellationRequested();
                yield return Row(page.Span, index);
            }
        }
    }

    /// <summary>Counts matching values using a vectorized scan of a single column.</summary>
    /// <param name="column">Zero-based column ordinal.</param>
    /// <param name="threshold">Inclusive lower bound.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Number of matching rows.</returns>
    public async ValueTask<long> CountAtLeastAsync(int column, long threshold, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns);
        token.ThrowIfCancellationRequested();
        long matches = 0;
        for (long number = PageManifest.First; number < Manifest.End; number++)
        {
            var page = await ReadAsync(number, token).ConfigureAwait(false);
            matches += ColumnPage.CountAtLeast(ColumnPage.Values(page.Span, column), threshold);
        }

        return matches;
    }

    /// <summary>Exposes this pinned generation to SQL through an application table function.</summary>
    /// <param name="name">Function name beginning with app_.</param>
    /// <param name="names">One SQL column name for each field, starting with the key.</param>
    /// <returns>A definition suitable for an application table extension.</returns>
    /// <exception cref="ArgumentException">The schema width differs from the file.</exception>
    public ApplicationTableFunction AsTable(string name, params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length != Columns)
        {
            throw new ArgumentException("Provide one name per column.", nameof(names));
        }

        var schema = Array.ConvertAll(names, static value => new ApplicationTableColumn(value, typeof(long)));
        return new(name, [], schema, BatchesAsync);
    }

    /// <summary>Streams bounded SQL batches of the pages that can contain requested rows.</summary>
    /// <param name="scan">Requested columns, key comparisons and row limit. The engine applies the complete query again.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Rows in schema order. Columns that were not requested are null.</returns>
    private IAsyncEnumerable<IReadOnlyList<object?[]>> BatchesAsync(ApplicationTableScan scan, CancellationToken token)
    {
        return EnumerateAsync();

        async IAsyncEnumerable<IReadOnlyList<object?[]>> EnumerateAsync()
        {
            const int batchSize = 128;
            token.ThrowIfCancellationRequested();
            var range = KeyRange.From(scan.Filters);
            var remaining = range.Low > range.High ? 0 : scan.Limit ?? long.MaxValue;
            if (remaining == 0)
            {
                yield break;
            }

            var batch = new List<object?[]>(batchSize);
            var isLast = false;
            for (var number = await SeekAsync(range.Low, token).ConfigureAwait(false); number < Manifest.End && !isLast; number++)
            {
                var page = await ReadAsync(number, token).ConfigureAwait(false);
                (var index, var end, isLast) = range.Locate(ColumnPage.Values(page.Span, 0));
                if (end - index >= remaining)
                {
                    end = index + (int)remaining;
                    isLast = true;
                }

                remaining -= end - index;
                for (; index < end; index++)
                {
                    token.ThrowIfCancellationRequested();
                    batch.Add(Project(page.Span, index, scan.Projection));
                    if (batch.Count < batchSize)
                    {
                        continue;
                    }

                    yield return batch;
                    batch = [];
                }
            }

            if (batch.Count != 0)
            {
                yield return batch;
            }
        }
    }

    /// <summary>Finds the first page that can contain a key or a greater one.</summary>
    /// <param name="key">Lower bound.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Physical page, or the end of this generation.</returns>
    private async ValueTask<long> SeekAsync(long key, CancellationToken token)
    {
        long low = PageManifest.First;
        var high = key == long.MinValue ? low : Manifest.End;
        while (low < high)
        {
            var middle = low + ((high - low) >> 1);
            var page = await ReadAsync(middle, token).ConfigureAwait(false);
            if (ColumnPage.Values(page.Span, 0)[^1] < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Reads a data page, which the cache verifies before it exposes any value.</summary>
    /// <param name="number">Physical page.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Validated bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<ReadOnlyMemory<byte>> ReadAsync(long number, CancellationToken token) => _cache.ReadAsync(number, Manifest, token);

    /// <summary>Materializes the requested columns of one row.</summary>
    /// <param name="page">Validated page.</param>
    /// <param name="index">Page-local ordinal.</param>
    /// <param name="columns">Requested column ordinals.</param>
    /// <returns>Row in schema order.</returns>
    private object?[] Project(ReadOnlySpan<byte> page, int index, IReadOnlyList<int> columns)
    {
        var row = new object?[Columns];
        for (var i = 0; i < columns.Count; i++)
        {
            row[columns[i]] = ColumnPage.Values(page, columns[i])[index];
        }

        return row;
    }

    /// <summary>Materializes just one selected row.</summary>
    /// <param name="page">Validated page.</param>
    /// <param name="index">Page-local ordinal.</param>
    /// <returns>Row in schema order.</returns>
    private long[] Row(ReadOnlySpan<byte> page, int index)
    {
        var row = new long[Columns];
        for (var i = 0; i < row.Length; i++)
        {
            row[i] = ColumnPage.Values(page, i)[index];
        }

        return row;
    }
}
