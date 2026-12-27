// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks object listing argument validation without external requests.</summary>
public sealed class HttpListingArgumentTests
{
    /// <summary>Maximum accepted pattern length.</summary>
    private const int MaximumPattern = 4096;

    /// <summary>Maximum accepted page count.</summary>
    private const int MaximumPages = 10_000;

    /// <summary>First unsupported page count.</summary>
    private const int ExcessivePages = MaximumPages + 1;

    /// <summary>Threads that share one bucket address.</summary>
    private const int SharingThreads = 4;

    /// <summary>New addresses that the threads share in turn.</summary>
    private const int SharedAddresses = 20_000;

    /// <summary>A local bucket address for public-overload validation.</summary>
    private static readonly Uri Bucket = new("http://127.0.0.1/bucket");

    /// <summary>Rejects null callback, bucket, prefix, pattern and client arguments.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        await Assert.That(async () => await HttpObject.ListS3Async(client, (Func<string?, CancellationToken, ValueTask<Uri>>)null!, "*", 1, CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async((Func<string?, CancellationToken, ValueTask<Uri>>)null!, "*", 1, CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, PageAddress, null!, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async(PageAddress, null!, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, null!, string.Empty, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async((Uri)null!, string.Empty, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, Bucket, null!, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async(Bucket, null!, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, Bucket, string.Empty, null!, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async(Bucket, string.Empty, null!, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async(null!, PageAddress, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.ListS3Async(null!, Bucket, string.Empty, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects empty and oversized patterns for both listing forms.</summary>
    /// <param name="oversized">Whether to use a pattern over the length limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidPatternIsRejected(bool oversized)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        var pattern = oversized ? new string('*', MaximumPattern + 1) : string.Empty;
        await Assert.That(async () => await HttpObject.ListS3Async(client, PageAddress, pattern, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.ListS3Async(PageAddress, pattern, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, Bucket, string.Empty, pattern, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.ListS3Async(Bucket, string.Empty, pattern, 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects page limits outside the supported inclusive range.</summary>
    /// <param name="pages">Invalid maximum page count.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(ExcessivePages)]
    [Arguments(int.MaxValue)]
    public async Task InvalidPageLimitIsRejected(int pages)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        await Assert.That(async () => await HttpObject.ListS3Async(client, PageAddress, "*", pages, CancellationToken.None).ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await HttpObject.ListS3Async(PageAddress, "*", pages, CancellationToken.None).ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await HttpObject.ListS3Async(client, Bucket, string.Empty, "*", pages, CancellationToken.None).ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await HttpObject.ListS3Async(Bucket, string.Empty, "*", pages, CancellationToken.None).ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects nonabsolute, unsafe or query-bearing bucket endpoints.</summary>
    /// <param name="address">Invalid bucket URI text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("relative/bucket")]
    [Arguments("http://example.invalid/bucket")]
    [Arguments("http://127.0.0.1/bucket?token=x")]
    [Arguments("http://127.0.0.1/bucket#fragment")]
    [Arguments("http://user@127.0.0.1/bucket")]
    [Arguments("file:///tmp/bucket")]
    public async Task InvalidBucketIsRejected(string address)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);
        await Assert.That(async () => await HttpObject.ListS3Async(client, uri, string.Empty, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await HttpObject.ListS3Async(uri, string.Empty, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Accepts an empty prefix and the inclusive page and pattern limits.</summary>
    /// <param name="pages">Supported page limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(MaximumPages)]
    public async Task ValidBoundsAndEmptyPrefixAreAccepted(int pages)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        var rows = await HttpObject.ListS3Async(client, Bucket, string.Empty, new('*', MaximumPattern), pages, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Accepts a loopback address that several threads read for the first time together.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SharedLoopbackAddressIsAccepted()
    {
        var address = Bucket;
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        using var barrier = new Barrier(SharingThreads, _ => address = new(Bucket.OriginalString));
        void Validate()
        {
            for (var round = 0; round < SharedAddresses; round++)
            {
                barrier.SignalAndWait();
                try
                {
                    _ = HttpObject.ListS3Async(address, string.Empty, "*", 1, CancellationToken.None);
                }
                catch (Exception exception)
                {
                    // Every thread must reach the next round, or the others wait at the barrier forever.
                    failures.Enqueue(exception);
                }
            }
        }

        var threads = new Task[SharingThreads];
        for (var index = 0; index < threads.Length; index++)
        {
            threads[index] = Task.Factory.StartNew(Validate, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        await Task.WhenAll(threads);
        await Assert.That(failures).IsEmpty();
    }

    /// <summary>Provides a trusted loopback URI to the callback listing overload.</summary>
    /// <param name="continuation">Continuation token.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>A local page address.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<Uri> PageAddress(string? continuation, CancellationToken token) => ValueTask.FromResult(Bucket);
}
