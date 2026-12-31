// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Limits the memory that SQL statements, subscriptions and page caches use together.</summary>
/// <remarks>
/// Create one budget and assign it to each database and page cache that shares it.
/// A statement leases its share before its first step and returns it when it ends. Statements wait for a lease in the order of their requests.
/// Page caches use the memory that no statement needs, and give pages back when a statement waits.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("Used = {UsedBytes}, Total = {TotalBytes}, Waiting = {WaitingStatements}")]
public sealed class MemoryBudget
{
    /// <summary>Protects all fields below. No code that runs under it takes another lock.</summary>
    private readonly Lock _gate = new();

    /// <summary>Statements without a lease, oldest first.</summary>
    private readonly LinkedList<Request> _waiting = [];

    /// <summary>Page caches that hold pages of this budget.</summary>
    private readonly List<IMemoryBudgetCache> _caches = [];

    /// <summary>Bytes of all leases and cached pages.</summary>
    private long _used;

    /// <summary>Highest value of the used bytes.</summary>
    private long _peak;

    /// <summary>Initializes a new instance of the <see cref="MemoryBudget"/> class.</summary>
    /// <param name="totalBytes">Limit for all statements and page caches together.</param>
    /// <param name="statementBytes">Lease of one statement. A lower <c>query_memory_bytes</c> of its session makes the lease smaller.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not positive, or one statement would exceed the total.</exception>
    public MemoryBudget(long totalBytes, long statementBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(statementBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(statementBytes, totalBytes);
        TotalBytes = totalBytes;
        StatementBytes = statementBytes;
    }

    /// <summary>Gets the limit for all statements and page caches together.</summary>
    public long TotalBytes { get; }

    /// <summary>Gets the largest lease of one statement.</summary>
    public long StatementBytes { get; }

    /// <summary>Gets the bytes that running statements have leased and page caches hold.</summary>
    public long UsedBytes
    {
        get
        {
            lock (_gate)
            {
                return _used;
            }
        }
    }

    /// <summary>Gets the highest number of used bytes since the budget was created.</summary>
    public long PeakBytes
    {
        get
        {
            lock (_gate)
            {
                return _peak;
            }
        }
    }

    /// <summary>Gets the number of statements that wait for a lease.</summary>
    public int WaitingStatements
    {
        get
        {
            lock (_gate)
            {
                return _waiting.Count;
            }
        }
    }

    /// <summary>Leases memory for one statement, after all earlier requests.</summary>
    /// <param name="bytes">Size of the lease, at most <see cref="TotalBytes"/>.</param>
    /// <param name="token">Stops waiting.</param>
    /// <returns>Lease owned by the caller. The caller must not hold another one.</returns>
    /// <exception cref="OperationCanceledException">The request was cancelled. It leaves nothing behind.</exception>
    internal async ValueTask<MemoryLease> LeaseAsync(long bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Enqueue(bytes) is { } request)
        {
            await using var registration = token.UnsafeRegister(_ => Cancel(request, token), null).ConfigureAwait(false);
            await request.Value.Granted.Task.ConfigureAwait(false);
        }

        return new(this, bytes);
    }

    /// <summary>Takes memory for a page unless the budget is full or a statement waits.</summary>
    /// <param name="cache">Cache that wants the page. The caller holds its lock.</param>
    /// <param name="bytes">Page size.</param>
    /// <returns>Whether the cache now owns the bytes.</returns>
    internal bool TryTakePage(IMemoryBudgetCache cache, long bytes)
    {
        lock (_gate)
        {
            if (_waiting.Count != 0 || !TryTake(bytes))
            {
                return false;
            }

            if (cache.ResidentBytes == 0)
            {
                _caches.Add(cache);
            }

            return true;
        }
    }

    /// <summary>Returns the bytes of evicted pages, and forgets a cache without pages.</summary>
    /// <param name="cache">Cache that evicted the pages. The caller holds its lock.</param>
    /// <param name="bytes">Size of the pages.</param>
    internal void ReleasePages(IMemoryBudgetCache cache, long bytes)
    {
        lock (_gate)
        {
            if (cache.ResidentBytes == 0)
            {
                _ = _caches.Remove(cache);
            }

            _used -= bytes;
            Serve();
        }
    }

    /// <summary>Returns the bytes of a lease, and serves waiting statements.</summary>
    /// <param name="bytes">Size of the lease.</param>
    internal void Release(long bytes)
    {
        lock (_gate)
        {
            _used -= bytes;
            Serve();
        }
    }

    /// <summary>Moves the size of one page from the largest cache to a smaller one when the budget is full.</summary>
    /// <param name="cache">Cache that loads a page. The caller does not hold its lock.</param>
    /// <param name="bytes">Page size.</param>
    internal void Balance(IMemoryBudgetCache cache, long bytes)
    {
        var largest = cache;
        lock (_gate)
        {
            if (bytes <= TotalBytes - _used)
            {
                return;
            }

            foreach (var other in _caches)
            {
                largest = other.ResidentBytes > largest.ResidentBytes ? other : largest;
            }
        }

        // A smaller difference would move the same page back and forth.
        if (largest.ResidentBytes - cache.ResidentBytes > bytes)
        {
            _ = largest.Trim(bytes);
        }
    }

    /// <summary>Takes the bytes of a lease at once, or queues the request and takes pages back from the caches.</summary>
    /// <param name="bytes">Size of the lease.</param>
    /// <returns>Queued request, or null when the caller owns the bytes.</returns>
    internal LinkedListNode<Request>? Enqueue(long bytes)
    {
        LinkedListNode<Request> request;
        IMemoryBudgetCache[] caches;
        long missing;
        lock (_gate)
        {
            var first = _waiting.Count == 0;
            if (first && TryTake(bytes))
            {
                return null;
            }

            // The free bytes count for the first request only. Caches cannot grow while a request waits.
            missing = first ? bytes - (TotalBytes - _used) : bytes;
            request = _waiting.AddLast(new Request(bytes));
            caches = [.. _caches];
        }

        foreach (var cache in caches)
        {
            missing -= cache.Trim(missing);
        }

        return request;
    }

    /// <summary>Removes a request that has no lease yet. The next request may fit into the free memory.</summary>
    /// <param name="request">Queued or granted request.</param>
    /// <param name="token">Cancelled token.</param>
    internal void Cancel(LinkedListNode<Request> request, CancellationToken token)
    {
        lock (_gate)
        {
            // Whoever comes first decides. A granted request keeps its lease, and its statement observes the token.
            if (request.Value.Granted.TrySetCanceled(token))
            {
                _waiting.Remove(request);
                Serve();
            }
        }
    }

    /// <summary>Grants waiting requests in order until one does not fit. The caller holds the lock.</summary>
    private void Serve()
    {
        while (_waiting.First is { } next && TryTake(next.Value.Bytes))
        {
            _waiting.RemoveFirst();
            next.Value.Granted.SetResult();
        }
    }

    /// <summary>Takes free memory. The caller holds the lock.</summary>
    /// <param name="bytes">Requested bytes.</param>
    /// <returns>Whether the bytes were free.</returns>
    private bool TryTake(long bytes)
    {
        if (bytes > TotalBytes - _used)
        {
            return false;
        }

        _used += bytes;
        _peak = Math.Max(_peak, _used);
        return true;
    }

    /// <summary>One statement that waits.</summary>
    /// <param name="bytes">Size of its lease.</param>
    internal sealed class Request(long bytes)
    {
        /// <summary>Gets the size of the lease.</summary>
        internal long Bytes => bytes;

        /// <summary>Gets the grant. Its continuation must not run under the lock.</summary>
        internal TaskCompletionSource Granted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
