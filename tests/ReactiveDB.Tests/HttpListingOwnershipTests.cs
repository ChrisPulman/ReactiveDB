// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks page resource ownership and independent overlapping listing enumerations.</summary>
public sealed class HttpListingOwnershipTests
{
    /// <summary>Key returned on the first page of each enumeration.</summary>
    private const string FirstKey = "first";

    /// <summary>Disposes page resources before yielding and does not request another page after early disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DisposesPageBeforeFirstItemAndStopsEarly()
    {
        using var template = HttpListingFixture.Page(HttpListingFixture.Entry(FirstKey), "next");
        var bytes = await template.Content.ReadAsByteArrayAsync();
        using var content = new TrackedContent(bytes);
        using var response = new TrackedResponse { Content = content };
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return response;
        });
        const int maximumPages = 2;
        var listing = HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", maximumPages, CancellationToken.None);
        await using (var cursor = listing.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Key).IsEqualTo(FirstKey);
            await Assert.That(response.Disposed).IsTrue();
            await Assert.That(content.Disposed).IsTrue();
        }

        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Starts two enumerations concurrently and proves early disposal of one does not stop the other's pagination.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ConcurrentEnumerationsHaveIndependentPagination()
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        const int maximumPages = 2;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var token = deadline.Token;
        var bothStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstPages = 0;
        var nextPages = 0;
        async ValueTask<Uri> Address(string? continuation, CancellationToken cancellationToken)
        {
            if (continuation is null)
            {
                if (Interlocked.Increment(ref firstPages) == maximumPages)
                {
                    _ = bothStarted.TrySetResult(true);
                }

                _ = await bothStarted.Task.WaitAsync(cancellationToken);
                return HttpListingFixture.Bucket;
            }

            _ = Interlocked.Increment(ref nextPages);
            return new(HttpListingFixture.Bucket, "?page=next");
        }

        var requests = 0;
        using var client = HttpFixture.Client(request =>
        {
            _ = Interlocked.Increment(ref requests);
            return request.RequestUri!.Query.Length == 0
                ? HttpListingFixture.Page(HttpListingFixture.Entry(FirstKey), "next")
                : HttpListingFixture.Page(HttpListingFixture.Entry("last"));
        });
        var listing = HttpObject.ListS3Async(client, Address, "*", maximumPages, token);
        await using var first = listing.GetAsyncEnumerator(token);
        await using var second = listing.GetAsyncEnumerator(token);
        var firstMove = first.MoveNextAsync().AsTask();
        var secondMove = second.MoveNextAsync().AsTask();
        await Assert.That(await firstMove).IsTrue();
        await Assert.That(await secondMove).IsTrue();
        await Assert.That(first.Current.Key).IsEqualTo(FirstKey);
        await Assert.That(second.Current.Key).IsEqualTo(FirstKey);
        await first.DisposeAsync();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current.Key).IsEqualTo("last");
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That(firstPages).IsEqualTo(maximumPages);
        await Assert.That(nextPages).IsEqualTo(1);
        const int expectedRequests = 3;
        await Assert.That(requests).IsEqualTo(expectedRequests);
    }

    /// <summary>Records response disposal independently of content disposal.</summary>
    [System.Diagnostics.DebuggerDisplay("Response disposed={Disposed}")]
    private sealed class TrackedResponse() : HttpResponseMessage(HttpStatusCode.OK)
    {
        /// <summary>Gets whether the listing released the response.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>Records disposal of buffered page content.</summary>
    /// <param name="bytes">Complete listing XML bytes.</param>
    [System.Diagnostics.DebuggerDisplay("Content disposed={Disposed}")]
    private sealed class TrackedContent(byte[] bytes) : ByteArrayContent(bytes)
    {
        /// <summary>Gets whether the listing released its content.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
