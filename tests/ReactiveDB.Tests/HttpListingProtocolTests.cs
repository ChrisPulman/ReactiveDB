// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks listing response protocol validation before parsing or yielding page entries.</summary>
public sealed class HttpListingProtocolTests
{
    /// <summary>Partial, redirect and error statuses are rejected even with an otherwise valid listing body.</summary>
    /// <param name="status">Rejected response status.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.PartialContent)]
    [Arguments(HttpStatusCode.NoContent)]
    [Arguments(HttpStatusCode.MovedPermanently)]
    [Arguments(HttpStatusCode.Found)]
    [Arguments(HttpStatusCode.TemporaryRedirect)]
    [Arguments(HttpStatusCode.PermanentRedirect)]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidResponseStatus(HttpStatusCode status) =>
        AssertRejectedAsync(() =>
        {
            var response = HttpListingFixture.Page(HttpListingFixture.Entry("item"));
            response.StatusCode = status;
            response.Headers.Location = HttpListingFixture.Bucket;
            return response;
        });

    /// <summary>Partial representations and encoded pages fail despite having a complete valid XML body.</summary>
    /// <param name="encoded">Whether to add a nonidentity encoding instead of a content range.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidRepresentationHeaders(bool encoded) =>
        AssertRejectedAsync(() =>
        {
            var response = HttpListingFixture.Page(HttpListingFixture.Entry("item"));
            if (encoded)
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }
            else
            {
                response.Content.Headers.ContentRange = new(0, 0, 1);
            }

            return response;
        });

    /// <summary>An oversized declared page is rejected without reading its body or allocating its declared length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedKnownLengthStopsBeforeBody()
    {
        using var content = new OversizedContent();
        await AssertRejectedAsync(() => new(HttpStatusCode.OK) { Content = content });
        await Assert.That(content.Serializations).IsEqualTo(0);
    }

    /// <summary>Asserts one identity GET fails before any listing entry can be returned.</summary>
    /// <param name="respond">Creates the invalid page response.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRejectedAsync(Func<HttpResponseMessage> respond)
    {
        var requests = 0;
        HttpMethod? method = null;
        string? encoding = null;
        string? range = null;
        using var client = HttpFixture.Client(request =>
        {
            requests++;
            method = request.Method;
            encoding = request.Headers.AcceptEncoding.ToString();
            range = request.Headers.Range?.ToString();
            return respond();
        });
        var error = await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            "*",
            1,
            CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(method).IsEqualTo(HttpMethod.Get);
        await Assert.That(encoding).IsEqualTo("identity");
        await Assert.That(range).IsNull();
        await Assert.That(error!.InnerException).IsNull();
    }

    /// <summary>Advertises an oversized body while recording any attempt to consume it.</summary>
    private sealed class OversizedContent : HttpContent
    {
        /// <summary>The first byte length above the accepted page bound.</summary>
        private const long OversizedLength = (4L * 1024 * 1024) + 1;

        /// <summary>Gets the number of body consumption attempts.</summary>
        internal int Serializations { get; private set; }

        /// <inheritdoc/>
        protected override bool TryComputeLength(out long length)
        {
            length = OversizedLength;
            return true;
        }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            Serializations++;
            return Task.CompletedTask;
        }
    }
}
