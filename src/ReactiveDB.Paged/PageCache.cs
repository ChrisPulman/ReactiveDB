// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB.Paged;

/// <summary>A bounded cache of immutable file pages. The caller owns the file.</summary>
internal sealed class PageCache : IAsyncDisposable
{
    /// <summary>The fixed file page size in bytes.</summary>
    internal const int PageSize = 16_384;

    /// <summary>The caller-owned file.</summary>
    private readonly FileStream _file;

    /// <summary>The maximum resident page count.</summary>
    private readonly long _capacity;

    /// <summary>Serializes reads and cache updates.</summary>
    private readonly Channel<int> _gate = Channel.CreateBounded<int>(1);

    /// <summary>Indexes resident pages.</summary>
    private readonly Dictionary<long, LinkedListNode<(long Number, byte[] Data)>> _pages = [];

    /// <summary>Orders pages from most to least recently used.</summary>
    private readonly LinkedList<(long Number, byte[] Data)> _lru = [];

    /// <summary>The current cached byte count.</summary>
    private long _residentBytes;

    /// <summary>The number of uncached read requests.</summary>
    private long _misses;

    /// <summary>The number of cached read requests.</summary>
    private long _hits;

    /// <summary>Whether the cache has stopped accepting reads, checked under the gate.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="PageCache"/> class.</summary>
    /// <param name="file">The caller-owned backing file.</param>
    /// <param name="budgetBytes">The cache byte budget.</param>
    internal PageCache(FileStream file, long budgetBytes)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfLessThan(budgetBytes, PageSize);
        _file = file;
        _capacity = budgetBytes / PageSize;
    }

    /// <summary>Gets the number of resident cached bytes.</summary>
    internal long ResidentBytes => Interlocked.Read(ref _residentBytes);

    /// <summary>Gets the uncached read request count.</summary>
    internal long Misses => Interlocked.Read(ref _misses);

    /// <summary>Gets the cached read request count.</summary>
    internal long Hits => Interlocked.Read(ref _hits);

    /// <summary>Waits for the active page read before clearing resident data and rejecting further reads.</summary>
    /// <returns>Completion of cache shutdown.</returns>
    public async ValueTask DisposeAsync()
    {
        await _gate.Writer.WriteAsync(0).ConfigureAwait(false);
        try
        {
            _closed = true;
            _pages.Clear();
            _lru.Clear();
            _ = Interlocked.Exchange(ref _residentBytes, 0);
        }
        finally
        {
            _ = _gate.Reader.TryRead(out _);
        }
    }

    /// <summary>Reads a complete immutable file page.</summary>
    /// <param name="pageNumber">The zero-based absolute page number.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The immutable page data.</returns>
    /// <exception cref="EndOfStreamException">The file does not contain a complete page.</exception>
    internal async ValueTask<ReadOnlyMemory<byte>> ReadAsync(long pageNumber, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageNumber);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageNumber, (long.MaxValue - PageSize) / PageSize);
        await _gate.Writer.WriteAsync(0, token).ConfigureAwait(false);
        try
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

            _ = Interlocked.Increment(ref _misses);
            if (_pages.Count >= _capacity)
            {
                var oldest = _lru.Last!;
                _ = _pages.Remove(oldest.Value.Number);
                _lru.RemoveLast();
                _ = Interlocked.Add(ref _residentBytes, -PageSize);
            }

            // Never pool these arrays: a returned page can outlive its cache entry.
            var data = new byte[PageSize];
            var offset = pageNumber * PageSize;
            var read = 0;
            while (read < PageSize)
            {
                var count = await RandomAccess.ReadAsync(_file.SafeFileHandle, data.AsMemory(read), offset + read, token).ConfigureAwait(false);
                if (count == 0)
                {
                    throw new EndOfStreamException($"Page {pageNumber} is incomplete.");
                }

                read += count;
            }

            token.ThrowIfCancellationRequested();
            var node = _lru.AddFirst((pageNumber, data));
            _pages.Add(pageNumber, node);
            _ = Interlocked.Add(ref _residentBytes, PageSize);
            return data;
        }
        finally
        {
            _ = _gate.Reader.TryRead(out _);
        }
    }
}
