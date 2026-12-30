// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;

namespace ReactiveDB.Paged;

/// <summary>A bounded cache of immutable, verified file pages. The caller owns the file.</summary>
/// <remarks>
/// The lock protects only the bookkeeping. Pages are read and verified outside it, so a slow read delays nobody except the readers of its page.
/// A page enters the budget when its read has succeeded. Until then its buffer belongs to its readers.
/// </remarks>
internal sealed class PageCache : IAsyncDisposable, IMemoryBudgetCache
{
    /// <summary>The fixed file page size in bytes.</summary>
    internal const int PageSize = 16_384;

    /// <summary>Reads the caller-owned file.</summary>
    private readonly PageReader _read;

    /// <summary>The maximum resident page count.</summary>
    private readonly long _capacity;

    /// <summary>Budget shared with statements and other caches, or null. Its lock is taken inside the lock of this cache, never the other way round.</summary>
    private readonly MemoryBudget? _budget;

    /// <summary>Protects all fields below.</summary>
    private readonly Lock _gate = new();

    /// <summary>Indexes resident pages.</summary>
    private readonly Dictionary<long, LinkedListNode<(long Number, byte[] Data)>> _pages = [];

    /// <summary>Orders pages from most to least recently used.</summary>
    private readonly LinkedList<(long Number, byte[] Data)> _lru = [];

    /// <summary>Reads that later readers of the same page can join.</summary>
    private readonly Dictionary<long, PageLoad> _loads = [];

    /// <summary>Reads that still use the file, including abandoned ones.</summary>
    private int _active;

    /// <summary>Signals that a closed cache no longer uses the file.</summary>
    private TaskCompletionSource? _idle;

    /// <summary>The current cached byte count.</summary>
    private long _residentBytes;

    /// <summary>The number of started page reads.</summary>
    private long _misses;

    /// <summary>The number of requests served without an own read.</summary>
    private long _hits;

    /// <summary>Whether the cache has stopped accepting reads.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="PageCache"/> class.</summary>
    /// <param name="file">The caller-owned backing file.</param>
    /// <param name="budgetBytes">The cache byte budget.</param>
    /// <param name="budget">Budget shared with statements and other caches, or null.</param>
    internal PageCache(FileStream file, long budgetBytes, MemoryBudget? budget = null)
        : this(Reader(file), budgetBytes, budget)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PageCache"/> class.</summary>
    /// <param name="read">Reads the backing file.</param>
    /// <param name="budgetBytes">The cache byte budget.</param>
    /// <param name="budget">Budget shared with statements and other caches, or null.</param>
    internal PageCache(PageReader read, long budgetBytes, MemoryBudget? budget = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(budgetBytes, PageSize);
        _read = read;
        _capacity = budgetBytes / PageSize;
        _budget = budget;
    }

    /// <summary>Gets the number of resident cached bytes.</summary>
    public long ResidentBytes => Interlocked.Read(ref _residentBytes);

    /// <summary>Gets the number of started page reads.</summary>
    internal long Misses => Interlocked.Read(ref _misses);

    /// <summary>Gets the number of requests served by a resident page or by the read of another request.</summary>
    internal long Hits => Interlocked.Read(ref _hits);

    /// <summary>Clears resident data, rejects further reads and waits until no read uses the file.</summary>
    /// <returns>Completion of cache shutdown.</returns>
    public async ValueTask DisposeAsync()
    {
        Task idle;
        lock (_gate)
        {
            _closed = true;
            _pages.Clear();
            _lru.Clear();
            var resident = Interlocked.Exchange(ref _residentBytes, 0);
            _budget?.ReleasePages(this, resident);
            _idle ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_active == 0)
            {
                _ = _idle.TrySetResult();
            }

            idle = _idle.Task;
        }

        await idle.ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public long Trim(long bytes)
    {
        lock (_gate)
        {
            var freed = 0L;
            while (freed < bytes && _pages.Count != 0)
            {
                Evict();
                freed += PageSize;
            }

            _budget!.ReleasePages(this, freed);
            return freed;
        }
    }

    /// <summary>Reads a complete immutable file page without verifying its content.</summary>
    /// <param name="pageNumber">The zero-based absolute page number.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The immutable page data.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<ReadOnlyMemory<byte>> ReadAsync(long pageNumber, CancellationToken token) => ReadAsync(pageNumber, null, token);

    /// <summary>Reads a complete immutable file page and verifies it once, before any reader receives it.</summary>
    /// <param name="pageNumber">The zero-based absolute page number.</param>
    /// <param name="manifest">Generation that contains the page. All generations of one file accept the same page.</param>
    /// <param name="token">Stops waiting. The read itself stops when no reader waits for it.</param>
    /// <returns>The immutable page data.</returns>
    /// <exception cref="EndOfStreamException">The file does not contain a complete page.</exception>
    /// <exception cref="InvalidDataException">The page is damaged or belongs to another store.</exception>
    internal async ValueTask<ReadOnlyMemory<byte>> ReadAsync(long pageNumber, PageManifest? manifest, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageNumber);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageNumber, (long.MaxValue - PageSize) / PageSize);
        PageLoad? load;
        Task<(byte[] Data, Exception? Failure)>? joined = null;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            token.ThrowIfCancellationRequested();
            if (_pages.TryGetValue(pageNumber, out var cached))
            {
                _lru.Remove(cached);
                _lru.AddFirst(cached);
                _ = Interlocked.Increment(ref _hits);
                return cached.Value.Data;
            }

            if (_loads.TryGetValue(pageNumber, out load))
            {
                joined = load.Join();
            }
            else
            {
                load = new(pageNumber);
                _loads.Add(pageNumber, load);
                _active++;
                _ = Interlocked.Increment(ref _misses);
            }
        }

        try
        {
            var (data, failure) = await (joined ?? LoadAsync(load, manifest)).WaitAsync(token).ConfigureAwait(false);
            if (failure is not null)
            {
                ExceptionDispatchInfo.Throw(failure);
            }

            if (joined is not null)
            {
                _ = Interlocked.Increment(ref _hits);
            }

            return data;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Leave(load);
            throw;
        }
    }

    /// <summary>Creates the reader of a file.</summary>
    /// <param name="file">Caller-owned file.</param>
    /// <returns>Reader that leaves the file position unchanged.</returns>
    private static PageReader Reader(FileStream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return (buffer, offset, token) => RandomAccess.ReadAsync(file.SafeFileHandle, buffer, offset, token);
    }

    /// <summary>Reads and verifies one page, then publishes it to the cache and to its readers.</summary>
    /// <param name="load">Registered read.</param>
    /// <param name="manifest">Generation that contains the page, or null.</param>
    /// <returns>Page, and the failure that prevents its use. A result cannot be lost when its reader has left.</returns>
    private async Task<(byte[] Data, Exception? Failure)> LoadAsync(PageLoad load, PageManifest? manifest)
    {
        // Never pool these arrays: a returned page can outlive its cache entry.
        var data = new byte[PageSize];
        Exception? failure = null;
        try
        {
            await FillAsync(data, load.Number, load.Token).ConfigureAwait(false);
            manifest?.ValidatePage(data, load.Number);
            MakeRoom();
        }
        catch (Exception error)
        {
            failure = error;
        }

        lock (_gate)
        {
            if (load.Readers != 0)
            {
                // A finished read counts itself, so that a reader that leaves now cannot stop it.
                load.Readers++;
                load.Dispose();
                _ = _loads.Remove(load.Number);
                if (failure is null && !_closed)
                {
                    Add(load.Number, data);
                }
            }

            _active--;
            if (_active == 0)
            {
                _ = _idle?.TrySetResult();
            }
        }

        // Nobody can join after the lock was released.
        _ = load.Joined?.TrySetResult((data, failure));
        return (data, failure);
    }

    /// <summary>Reads until the page is complete.</summary>
    /// <param name="data">Page buffer.</param>
    /// <param name="number">Physical page.</param>
    /// <param name="token">Cancels the read.</param>
    /// <returns>Completion of the read.</returns>
    /// <exception cref="EndOfStreamException">The file does not contain a complete page.</exception>
    private async ValueTask FillAsync(byte[] data, long number, CancellationToken token)
    {
        var read = 0;
        while (read < PageSize)
        {
            var count = await _read(data.AsMemory(read), (number * PageSize) + read, token).ConfigureAwait(false);
            if (count == 0)
            {
                throw new EndOfStreamException($"Page {number} is incomplete.");
            }

            read += count;
        }
    }

    /// <summary>Asks the largest cache of a full shared budget for one page, unless this cache is at its own limit. The caller does not hold the lock.</summary>
    private void MakeRoom()
    {
        if (_budget is not null && ResidentBytes < _capacity * PageSize)
        {
            _budget.Balance(this, PageSize);
        }
    }

    /// <summary>Makes a page resident and evicts the least recently used one when a budget is full. The caller holds the lock.</summary>
    /// <param name="number">Physical page.</param>
    /// <param name="data">Verified page.</param>
    private void Add(long number, byte[] data)
    {
        if (_pages.Count >= _capacity || _budget?.TryTakePage(this, PageSize) == false)
        {
            if (_pages.Count == 0)
            {
                // Statements use the whole shared budget. The readers keep the page, the cache does not.
                return;
            }

            // The new page takes over the bytes of the old one.
            Evict();
        }

        _pages.Add(number, _lru.AddFirst((number, data)));
        _ = Interlocked.Add(ref _residentBytes, PageSize);
    }

    /// <summary>Removes the least recently used page without returning its bytes to the shared budget. The caller holds the lock.</summary>
    private void Evict()
    {
        _ = _pages.Remove(_lru.Last!.Value.Number);
        _lru.RemoveLast();
        _ = Interlocked.Add(ref _residentBytes, -PageSize);
    }

    /// <summary>Removes a canceled reader and stops the read when it was the last one.</summary>
    /// <param name="load">Read that the reader waited for.</param>
    private void Leave(PageLoad load)
    {
        lock (_gate)
        {
            load.Readers--;
            if (load.Readers != 0)
            {
                return;
            }

            _ = _loads.Remove(load.Number);
        }

        load.Abandon();
    }
}
