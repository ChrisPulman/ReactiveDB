// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Paged;
using ReactiveDB.PowerLoss;

namespace ReactiveDB.Paged.Tests;

/// <summary>Checks parallel page reads with reads that the test controls.</summary>
public sealed class PageCacheLoadTests
{
    /// <summary>First page number.</summary>
    private const long First = 5;

    /// <summary>Second page number.</summary>
    private const long Second = 6;

    /// <summary>Third page number.</summary>
    private const long Third = 7;

    /// <summary>A pending read delays neither other pages nor hits, and evictions during it keep the budget exact.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task SlowReadDoesNotDelayOtherPages(CancellationToken token)
    {
        const int expectedMisses = 4;
        var file = new ControlledFile();
        await using var cache = new PageCache(file.Reader, PageCache.PageSize);
        var slow = cache.ReadAsync(First, token).AsTask();
        var pending = await file.NextAsync(First);
        await AssertReadAsync(cache, file, Second, token);
        await Assert.That((await cache.ReadAsync(Second, token)).Span[0]).IsEqualTo((byte)Second);
        await AssertReadAsync(cache, file, Third, token);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
        await Assert.That(slow.IsCompleted).IsFalse();
        pending.Complete();
        await Assert.That((await slow).Span[^1]).IsEqualTo((byte)First);
        await Assert.That((await cache.ReadAsync(First, token)).Span[0]).IsEqualTo((byte)First);
        await AssertReadAsync(cache, file, Third, token);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
        await Assert.That(cache.Misses).IsEqualTo((long)expectedMisses);
        await Assert.That(cache.Hits).IsEqualTo(1L + 1L);
    }

    /// <summary>A canceled reader leaves the shared read to the other readers.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CanceledReaderKeepsSharedRead(CancellationToken token)
    {
        var file = new ControlledFile();
        await using var cache = new PageCache(file.Reader, PageCache.PageSize);
        using var canceled = new CancellationTokenSource();
        var first = cache.ReadAsync(First, canceled.Token).AsTask();
        var request = await file.NextAsync(First);
        var second = cache.ReadAsync(First, token).AsTask();
        var third = cache.ReadAsync(First, token).AsTask();
        await canceled.CancelAsync();
        await Assert.That(async () => await first).Throws<OperationCanceledException>();
        await Assert.That(request.Token.IsCancellationRequested).IsFalse();
        await Assert.That(cache.Hits).IsEqualTo(0L);
        request.Complete();
        await Assert.That((await second).Span[0]).IsEqualTo((byte)First);
        await Assert.That((await third).Span[0]).IsEqualTo((byte)First);
        await Assert.That(cache.Misses).IsEqualTo(1L);
        await Assert.That(cache.Hits).IsEqualTo(1L + 1L);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
    }

    /// <summary>The last canceled reader stops the read. A later reader starts a new one, and the late result of the old one is ignored.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task LastCanceledReaderStopsRead(CancellationToken token)
    {
        var file = new ControlledFile();
        await using var cache = new PageCache(file.Reader, PageCache.PageSize);
        using var canceled = new CancellationTokenSource();
        var first = cache.ReadAsync(First, canceled.Token).AsTask();
        var second = cache.ReadAsync(First, canceled.Token).AsTask();
        var abandoned = await file.NextAsync(First);
        await canceled.CancelAsync();
        await Assert.That(async () => await first).Throws<OperationCanceledException>();
        await Assert.That(async () => await second).Throws<OperationCanceledException>();
        await Assert.That(abandoned.Token.IsCancellationRequested).IsTrue();
        await AssertReadAsync(cache, file, First, token);
        abandoned.Complete();
        await cache.DisposeAsync();
        await Assert.That(cache.Misses).IsEqualTo(1L + 1L);
        await Assert.That(cache.Hits).IsEqualTo(0L);
    }

    /// <summary>A failed read reaches all its readers and leaves no page and no budget behind.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task FailureReachesAllReaders(CancellationToken token)
    {
        var file = new ControlledFile();
        await using var cache = new PageCache(file.Reader, PageCache.PageSize);
        await AssertReadAsync(cache, file, Second, token);
        var first = cache.ReadAsync(First, token).AsTask();
        var second = cache.ReadAsync(First, token).AsTask();
        (await file.NextAsync(First)).Bytes.SetException(new IOException("Injected read failure."));
        await Assert.That(async () => await first).Throws<IOException>();
        await Assert.That(async () => await second).Throws<IOException>();
        await Assert.That(cache.Hits).IsEqualTo(0L);
        await Assert.That((await cache.ReadAsync(Second, token)).Span[0]).IsEqualTo((byte)Second);
        await AssertReadAsync(cache, file, First, token);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
    }

    /// <summary>Disposal waits for every read that uses the file, also an abandoned one, and keeps nothing resident.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task DisposalWaitsForAllReads(CancellationToken token)
    {
        var file = new ControlledFile();
        var cache = new PageCache(file.Reader, PageCache.PageSize);
        using var canceled = new CancellationTokenSource();
        var left = cache.ReadAsync(First, canceled.Token).AsTask();
        var abandoned = await file.NextAsync(First);
        await canceled.CancelAsync();
        await Assert.That(async () => await left).Throws<OperationCanceledException>();
        var active = cache.ReadAsync(Second, token).AsTask();
        var request = await file.NextAsync(Second);
        var disposal = cache.DisposeAsync().AsTask();
        await Assert.That(async () => await cache.ReadAsync(Second, token)).Throws<ObjectDisposedException>();
        request.Complete();
        await Assert.That((await active).Span[0]).IsEqualTo((byte)Second);
        await Assert.That(disposal.IsCompleted).IsFalse();
        abandoned.Bytes.SetException(new OperationCanceledException());
        await disposal;
        await cache.DisposeAsync();
        await Assert.That(cache.ResidentBytes).IsEqualTo(0L);
    }

    /// <summary>Parallel readers of many pages receive the right content while pages are evicted.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ParallelReadersSurviveEviction(CancellationToken token)
    {
        const int readers = 16;
        const int reads = 400;
        const int pages = 12;
        const int residentPages = 3;
        await using var cache = new PageCache(ReadPageAsync, residentPages * PageCache.PageSize);
        var work = new Task<bool>[readers];
        for (var reader = 0; reader < readers; reader++)
        {
            var random = new SeededSequence(reader);
            work[reader] = Task.Run(async () =>
            {
                var valid = true;
                for (var index = 0; index < reads; index++)
                {
                    var number = random.Next(0, pages);
                    var page = await cache.ReadAsync(number, token);
                    valid &= !page.Span.ContainsAnyExcept((byte)number) && cache.ResidentBytes <= residentPages * PageCache.PageSize;
                }

                return valid;
            });
        }

        await Assert.That(await Task.WhenAll(work)).DoesNotContain(false);
        await Assert.That(cache.Hits + cache.Misses).IsEqualTo((long)readers * reads);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)residentPages * PageCache.PageSize);
    }

    /// <summary>Provides generated pages in several parts, so that reads interleave.</summary>
    /// <param name="buffer">Page buffer.</param>
    /// <param name="offset">File position.</param>
    /// <param name="token">Cancellation of the read.</param>
    /// <returns>Bytes read.</returns>
    private static async ValueTask<int> ReadPageAsync(Memory<byte> buffer, long offset, CancellationToken token)
    {
        const int part = 10_000;
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        var count = Math.Min(part, buffer.Length);
        buffer.Span[..count].Fill((byte)(offset / PageCache.PageSize));
        return count;
    }

    /// <summary>Reads a page that is not resident.</summary>
    /// <param name="cache">Tested cache.</param>
    /// <param name="file">Controlled file.</param>
    /// <param name="page">Physical page.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertReadAsync(PageCache cache, ControlledFile file, long page, CancellationToken token)
    {
        var read = cache.ReadAsync(page, token).AsTask();
        (await file.NextAsync(page)).Complete();
        await Assert.That((await read.WaitAsync(token)).Span[0]).IsEqualTo((byte)page);
    }
}
