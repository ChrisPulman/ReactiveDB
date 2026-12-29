// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Paged.Tests;

/// <summary>Exercises immutable page caching, limits and cancellation.</summary>
public sealed class PageCacheTests
{
    /// <summary>A two-page budget and page offset.</summary>
    private const int Two = 2;

    /// <summary>The fixture page count.</summary>
    private const int Three = 3;

    /// <summary>The expected eviction miss count.</summary>
    private const int Four = 4;

    /// <summary>The incomplete page byte count.</summary>
    private const int PartialLength = 5;

    /// <summary>The caller's original cursor position.</summary>
    private const int InitialPosition = 17;

    /// <summary>The concurrent request count.</summary>
    private const int ReaderCount = 32;

    /// <summary>The expected shared-page hits.</summary>
    private const int ReaderHits = ReaderCount - 1;

    /// <summary>The file stream buffer size.</summary>
    private const int BufferSize = 4_096;

    /// <summary>Verifies absolute reads preserve the caller's stream cursor.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsAbsolutePagesAndLeavesFilePositionUntouched()
    {
        await using var file = CreateFile(Three);
        file.Position = InitialPosition;
        await using var cache = new PageCache(file, PageCache.PageSize * Two);
        var page = await cache.ReadAsync(Two, default);
        await Assert.That(page.Length).IsEqualTo(PageCache.PageSize);
        await Assert.That(page.Span[0]).IsEqualTo((byte)Three);
        await Assert.That(page.Span[^1]).IsEqualTo((byte)Three);
        await Assert.That(file.Position).IsEqualTo((long)InitialPosition);
        await Assert.That(cache.Misses).IsEqualTo(1L);
        await Assert.That(cache.Hits).IsEqualTo(0L);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
    }

    /// <summary>Verifies hit promotion, eviction and retained page stability.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EvictsLeastRecentlyUsedWithoutChangingReturnedPages()
    {
        await using var file = CreateFile(Three);
        await using var cache = new PageCache(file, (PageCache.PageSize * Two) + 1);
        var original = await cache.ReadAsync(0, default);
        _ = await cache.ReadAsync(1, default);
        _ = await cache.ReadAsync(0, default);
        _ = await cache.ReadAsync(Two, default);
        _ = await cache.ReadAsync(0, default);
        _ = await cache.ReadAsync(1, default);
        await Assert.That(cache.Hits).IsEqualTo(Two);
        await Assert.That(cache.Misses).IsEqualTo(Four);
        await Assert.That(cache.ResidentBytes).IsEqualTo(PageCache.PageSize * Two);
        await Assert.That(original.Span[0]).IsEqualTo((byte)1);
        await Assert.That(original.Span[^1]).IsEqualTo((byte)1);
    }

    /// <summary>Verifies concurrent requests load a shared page only once.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentSamePageReadsShareOneCachedPage()
    {
        await using var file = CreateFile(1);
        await using var cache = new PageCache(file, PageCache.PageSize);
        var requests = new Task<ReadOnlyMemory<byte>>[ReaderCount];
        for (var i = 0; i < requests.Length; i++)
        {
            requests[i] = cache.ReadAsync(0, default).AsTask();
        }

        var results = await Task.WhenAll(requests);
        foreach (var page in results)
        {
            await Assert.That(page.Span[0]).IsEqualTo((byte)1);
        }

        await Assert.That(cache.Misses).IsEqualTo(1L);
        await Assert.That(cache.Hits).IsEqualTo(ReaderHits);
        await Assert.That(cache.ResidentBytes).IsEqualTo((long)PageCache.PageSize);
    }

    /// <summary>Verifies constructor and offset validation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidArgumentsAreRejected()
    {
        await using var file = CreateFile(1);
        await Assert.That(static () => new PageCache((FileStream)null!, PageCache.PageSize)).Throws<ArgumentNullException>();
        await Assert.That(() => new PageCache(file, PageCache.PageSize - 1)).Throws<ArgumentOutOfRangeException>();
        await using var cache = new PageCache(file, PageCache.PageSize);
        await Assert.That(async () => await cache.ReadAsync(-1, default)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await cache.ReadAsync(long.MaxValue, default)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies failed reads leave the cache usable.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IncompletePagesAreNotCachedAndFailureReleasesGate()
    {
        await using var file = CreateFile(1);
        file.SetLength(PageCache.PageSize + PartialLength);
        await using var cache = new PageCache(file, PageCache.PageSize);
        await Assert.That(async () => await cache.ReadAsync(1, default)).Throws<EndOfStreamException>();
        await Assert.That(cache.ResidentBytes).IsEqualTo(0L);
        await Assert.That(async () => await cache.ReadAsync(Two, default)).Throws<EndOfStreamException>();
        var page = await cache.ReadAsync(0, default);
        await Assert.That(page.Span[0]).IsEqualTo((byte)1);
        await Assert.That(cache.Misses).IsEqualTo(Three);
    }

    /// <summary>Verifies cancelled requests leave counters and cache unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationDoesNotPoisonCacheOrCountAsRead()
    {
        await using var file = CreateFile(1);
        await using var cache = new PageCache(file, PageCache.PageSize);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cache.ReadAsync(0, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(cache.Misses).IsEqualTo(0L);
        _ = await cache.ReadAsync(0, default);
        await Assert.That(async () => await cache.ReadAsync(0, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(cache.Hits).IsEqualTo(0L);
        _ = await cache.ReadAsync(0, default);
        await Assert.That(cache.Hits).IsEqualTo(1L);
    }

    /// <summary>Disposal lets a pending read finish, releases resident pages and rejects later reads.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DisposalClearsResidentAccounting()
    {
        await using var file = CreateFile(Two);
        var cache = new PageCache(file, PageCache.PageSize);
        var page = await cache.ReadAsync(0, default);
        var next = cache.ReadAsync(1, default);
        await cache.DisposeAsync();
        await Assert.That((await next).Span[0]).IsEqualTo((byte)Two);
        await Assert.That(cache.ResidentBytes).IsEqualTo(0L);
        await Assert.That(page.Span[0]).IsEqualTo((byte)1);
        await Assert.That(async () => await cache.ReadAsync(0, default)).Throws<ObjectDisposedException>();
    }

    /// <summary>Creates an independent delete-on-close backing file.</summary>
    /// <param name="pages">The number of complete pages to write.</param>
    /// <returns>The caller-owned file.</returns>
    private static FileStream CreateFile(int pages)
    {
        var file = new FileStream(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        for (var i = 0; i < pages; i++)
        {
            var data = new byte[PageCache.PageSize];
            Array.Fill(data, (byte)(i + 1));
            file.Write(data);
        }

        file.Flush();
        return file;
    }
}
