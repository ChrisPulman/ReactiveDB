// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using ReactiveDB.Paged;

namespace ReactiveDB.Paged.Tests;

/// <summary>A file whose page reads complete only when the test allows it.</summary>
internal sealed class ControlledFile
{
    /// <summary>Started reads by page, in order.</summary>
    private readonly ConcurrentDictionary<long, Channel<Request>> _requests = new();

    /// <summary>Gets the reader for a cache.</summary>
    internal PageReader Reader => ReadAsync;

    /// <summary>Waits for the next started read of a page.</summary>
    /// <param name="page">Physical page.</param>
    /// <returns>Suspended read.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<Request> NextAsync(long page) => Requests(page).Reader.ReadAsync().AsTask().WaitAsync(TestHangGuard.Duration);

    /// <summary>Gets the started reads of a page.</summary>
    /// <param name="page">Physical page.</param>
    /// <returns>Reads in order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Channel<Request> Requests(long page) => _requests.GetOrAdd(page, static _ => Channel.CreateUnbounded<Request>());

    /// <summary>Suspends one read.</summary>
    /// <param name="buffer">Page buffer.</param>
    /// <param name="offset">File position.</param>
    /// <param name="token">Cancellation of the read.</param>
    /// <returns>Bytes that the test provides.</returns>
    private async ValueTask<int> ReadAsync(Memory<byte> buffer, long offset, CancellationToken token)
    {
        var page = offset / PageCache.PageSize;
        var request = new Request(token);
        _ = Requests(page).Writer.TryWrite(request);
        var count = Math.Min(buffer.Length, await request.Bytes.Task);
        buffer.Span[..count].Fill((byte)page);
        return count;
    }

    /// <summary>One suspended read.</summary>
    /// <param name="token">Cancellation of the read.</param>
    internal sealed class Request(CancellationToken token)
    {
        /// <summary>Gets the cancellation that the cache gave to the read.</summary>
        internal CancellationToken Token => token;

        /// <summary>Gets the result of the read. A read that ignores cancellation, as some systems do, still completes here.</summary>
        internal TaskCompletionSource<int> Bytes { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completes the page.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete() => Bytes.SetResult(PageCache.PageSize);
    }
}
