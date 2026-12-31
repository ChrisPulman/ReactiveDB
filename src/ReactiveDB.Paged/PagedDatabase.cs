// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB.Paged;

/// <summary>Owns a demand-paged, append-only .dbrx file of key-ordered signed integer columns.</summary>
/// <remarks>One writer at a time. Finish all readers before disposing the file.</remarks>
[System.Diagnostics.DebuggerDisplay("Version = {Current.Version}, Count = {Current.Count}")]
public sealed class PagedDatabase : IAsyncDisposable
{
    /// <summary>Exclusive local storage.</summary>
    private readonly FileStream _file;

    /// <summary>Publishes a commit slot after the data barrier.</summary>
    private readonly Action<PageManifest, FileStream> _publish;

    /// <summary>Resident data pages.</summary>
    private readonly PageCache _cache;

    /// <summary>Serializes appends and shutdown.</summary>
    private readonly Channel<byte> _writer = Channel.CreateBounded<byte>(1);

    /// <summary>Coordinates initial delivery with publication.</summary>
    private readonly Lock _gate = new();

    /// <summary>One pending snapshot per subscriber.</summary>
    private readonly List<Channel<PagedSnapshot>> _observers = [];

    /// <summary>Most recent completed commit.</summary>
    private PagedSnapshot _current;

    /// <summary>Rejects writes after a header write of unknown outcome.</summary>
    private bool _uncertain;

    /// <summary>Whether shutdown has started.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="PagedDatabase"/> class.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="manifest">Latest commit.</param>
    /// <param name="cacheBytes">Page cache capacity.</param>
    /// <param name="publish">Commit slot writer and final durability barrier.</param>
    /// <param name="budget">Budget shared with statements and other caches, or null.</param>
    internal PagedDatabase(FileStream file, PageManifest manifest, long cacheBytes, Action<PageManifest, FileStream> publish, MemoryBudget? budget = null)
    {
        _file = file;
        _publish = publish;
        _cache = new(file, cacheBytes, budget);
        _current = new(_cache, manifest);
    }

    /// <summary>Gets the latest committed generation without loading rows.</summary>
    public PagedSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Gets resident cache payload bytes.</summary>
    public long ResidentBytes => _cache.ResidentBytes;

    /// <summary>Gets successful cache lookups.</summary>
    public long Hits => _cache.Hits;

    /// <summary>Gets page loads attempted.</summary>
    public long Misses => _cache.Misses;

    /// <summary>Creates a new column file or reopens an existing one with the same schema width.</summary>
    /// <param name="path">Local file path. Extensionless names receive .dbrx.</param>
    /// <param name="columns">Number of signed 64-bit fields, from one to 64.</param>
    /// <param name="cacheBytes">Data page cache budget. Minimum one 16 KiB page.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>The database owning the file lock.</returns>
    /// <exception cref="InvalidDataException">The existing file is empty, shortened or damaged, or has another schema width.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<PagedDatabase> OpenAsync(string path, int columns, long cacheBytes, CancellationToken token) =>
        OpenFileAsync(path, columns, cacheBytes, null, token);

    /// <summary>Opens a column file like <see cref="OpenAsync(string, int, long, CancellationToken)"/>, with a page cache that shares a budget.</summary>
    /// <param name="path">Local file path. Extensionless names receive .dbrx.</param>
    /// <param name="columns">Number of signed 64-bit fields, from one to 64.</param>
    /// <param name="cacheBytes">Largest size of this page cache. Minimum one 16 KiB page.</param>
    /// <param name="budget">Budget shared with statements and other page caches. The cache gives pages back when a statement waits.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>The database owning the file lock.</returns>
    /// <exception cref="InvalidDataException">The existing file is empty, shortened or damaged, or has another schema width.</exception>
    public static Task<PagedDatabase> OpenAsync(string path, int columns, long cacheBytes, MemoryBudget budget, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return OpenFileAsync(path, columns, cacheBytes, budget, token);
    }

    /// <summary>Commits a stream of rows in ascending key order as one generation.</summary>
    /// <param name="rows">Rows starting above the previous maximum key.</param>
    /// <param name="token">Cancels staging before publication.</param>
    /// <returns>Published generation, unchanged for empty input.</returns>
    /// <exception cref="InvalidOperationException">A prior commit needs recovery.</exception>
    public async ValueTask<long> AppendAsync(IAsyncEnumerable<long[]> rows, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(rows);
        await _writer.Writer.WriteAsync(0, token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_uncertain)
            {
                throw new InvalidOperationException("Reopen the database to resolve the previous commit.");
            }

            var before = Current.Manifest.Identify();
            var next = await StageAsync(before, rows, token).ConfigureAwait(false);
            if (next.Count == before.Count)
            {
                return before.Version;
            }

            RandomAccess.FlushToDisk(_file.SafeFileHandle);
            token.ThrowIfCancellationRequested();
            var snapshot = new PagedSnapshot(_cache, next);
            _uncertain = true;
            _publish(next, _file);

            // Without this record, later damage of the new slot would look like an interrupted write.
            _publish(before with { Confirmed = next.Version }, _file);
            _uncertain = false;
            lock (_gate)
            {
                Volatile.Write(ref _current, snapshot);
                foreach (var observer in _observers)
                {
                    _ = observer.Writer.TryWrite(snapshot);
                }
            }

            return next.Version;
        }
        finally
        {
            _ = _writer.Reader.TryRead(out _);
        }
    }

    /// <summary>Watches the current snapshot followed by coalesced commits, without polling.</summary>
    /// <param name="token">Subscription cancellation.</param>
    /// <returns>Snapshots valid for the file lifetime.</returns>
    public async IAsyncEnumerable<PagedSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken token)
    {
        var channel = Channel.CreateBounded<PagedSnapshot>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _observers.Add(channel);
            _ = channel.Writer.TryWrite(Current);
        }

        try
        {
            while (await channel.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                while (channel.Reader.TryRead(out var value))
                {
                    yield return value;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _ = _observers.Remove(channel);
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _writer.Writer.WriteAsync(0).ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }

                _closed = true;
                foreach (var channel in _observers)
                {
                    _ = channel.Writer.TryComplete();
                }

                _observers.Clear();
            }

            await _cache.DisposeAsync().ConfigureAwait(false);
            await _file.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _ = _writer.Reader.TryRead(out _);
        }
    }

    /// <summary>Opens the supplied owned stream, releasing it if recovery fails.</summary>
    /// <param name="file">Exclusive stream whose ownership is transferred to the database.</param>
    /// <param name="columns">Validated schema width.</param>
    /// <param name="cacheBytes">Validated cache budget.</param>
    /// <param name="token">Open cancellation.</param>
    /// <param name="budget">Budget shared with statements and other caches, or null.</param>
    /// <returns>The database owning the stream.</returns>
    internal static async Task<PagedDatabase> OpenAsync(FileStream file, int columns, long cacheBytes, CancellationToken token, MemoryBudget? budget = null)
    {
        Exception failure;
        try
        {
            var header = await ManifestRecovery.OpenAsync(file, columns, token).ConfigureAwait(false);
            return new(file, header, cacheBytes, static (slot, stream) => slot.Publish(stream), budget);
        }
        catch (Exception error)
        {
            failure = error;
        }

        await file.DisposeAsync().ConfigureAwait(false);
        return await ValueTask.FromException<PagedDatabase>(failure).ConfigureAwait(false);
    }

    /// <summary>Validates the arguments and opens the file.</summary>
    /// <param name="path">Local file path. Extensionless names receive .dbrx.</param>
    /// <param name="columns">Schema width.</param>
    /// <param name="cacheBytes">Cache budget.</param>
    /// <param name="budget">Shared budget, or null.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>The database owning the file lock.</returns>
    private static async Task<PagedDatabase> OpenFileAsync(string path, int columns, long cacheBytes, MemoryBudget? budget, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _ = ColumnPage.Capacity(columns);
        ArgumentOutOfRangeException.ThrowIfLessThan(cacheBytes, PageCache.PageSize);
        token.ThrowIfCancellationRequested();
        if (!Path.HasExtension(path))
        {
            path += DatabaseFile.FileExtension;
        }

        return await OpenAsync(PagedFile.Open(Path.GetFullPath(path), columns, StorageBarrier.Platform), columns, cacheBytes, token, budget).ConfigureAwait(false);
    }

    /// <summary>Stages only whole pages beyond the visible generation, reusing any abandoned tail.</summary>
    /// <param name="before">Last committed boundary.</param>
    /// <param name="rows">Incoming rows.</param>
    /// <param name="token">Staging cancellation.</param>
    /// <returns>Candidate manifest.</returns>
    /// <exception cref="ArgumentException">Shape mismatch or out-of-order key.</exception>
    private async Task<PageManifest> StageAsync(PageManifest before, IAsyncEnumerable<long[]> rows, CancellationToken token)
    {
        var capacity = ColumnPage.WriteCapacity(before.Columns);
        var batch = new List<long[]>(capacity);
        var count = before.Count;
        var last = before.LastKey;
        var number = before.End;
        var cursor = rows.GetAsyncEnumerator(token);
        Exception? failure = null;
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                token.ThrowIfCancellationRequested();
                if (row is null || row.Length != before.Columns || (count != 0 && row[0] <= last))
                {
                    throw new ArgumentException("Each row must match the schema and increase the first column.", nameof(rows));
                }

                last = row[0];
                count = checked(count + 1);
                batch.Add((long[])row.Clone());
                if (batch.Count < capacity)
                {
                    continue;
                }

                await WriteAsync(number, batch, before.Store, token).ConfigureAwait(false);
                number = checked(number + 1);
                batch.Clear();
            }
        }
        catch (Exception error)
        {
            failure = error;
        }

        await cursor.DisposeAsync().ConfigureAwait(false);
        if (failure is not null)
        {
            await ValueTask.FromException(failure).ConfigureAwait(false);
        }

        if (batch.Count != 0)
        {
            await WriteAsync(number, batch, before.Store, token).ConfigureAwait(false);
            number = checked(number + 1);
        }

        return count == before.Count ? before : new(checked(before.Version + 1), before.Columns, count, number, last) { Store = before.Store, Tagged = before.Tagged };
    }

    /// <summary>Writes an uncommitted immutable page.</summary>
    /// <param name="number">Physical page.</param>
    /// <param name="batch">Rows to encode.</param>
    /// <param name="store">Identity of this store.</param>
    /// <param name="token">Staging cancellation.</param>
    /// <returns>Write completion.</returns>
    private ValueTask WriteAsync(long number, List<long[]> batch, Guid store, CancellationToken token)
    {
        var bytes = ColumnPage.Encode(number, Current.Columns, batch);
        ColumnPage.Tag(bytes, store);
        return RandomAccess.WriteAsync(_file.SafeFileHandle, bytes, checked(number * PageCache.PageSize), token);
    }
}
