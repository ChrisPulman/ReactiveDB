// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Creates deterministic HTTP responses without network access.</summary>
internal static class HttpFixture
{
    /// <summary>Gets the test address containing a query value.</summary>
    internal static Uri Address { get; } = new("https://example.invalid/data?token=hidden");

    /// <summary>Creates a client backed by a synchronous response callback.</summary>
    /// <param name="respond">Produces a response for each request.</param>
    /// <returns>A caller-owned client.</returns>
    internal static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond) => new(new Handler(respond));

    /// <summary>Creates a client for an asynchronous test transport.</summary>
    /// <param name="handler">Test transport owned by the caller.</param>
    /// <returns>A scoped test client.</returns>
    internal static HttpClient Client(HttpMessageHandler handler) => new(handler, disposeHandler: false);

    /// <summary>Creates a partial-content response with an exact range and strong entity tag.</summary>
    /// <param name="offset">First response byte offset.</param>
    /// <param name="total">Complete object length.</param>
    /// <param name="bytes">Bytes in the response body.</param>
    /// <param name="tag">Unquoted strong entity tag.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage Partial(long offset, long total, byte[] bytes, string tag = "v1")
    {
        var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentRange = new(offset, checked(offset + bytes.LongLength - 1), total);
        response.Headers.ETag = new($"\"{tag}\"");
        return response;
    }

    /// <summary>Creates a successful complete-object response.</summary>
    /// <param name="bytes">Bytes in the response body.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage Full(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    /// <summary>Delegates each request to the supplied test callback.</summary>
    /// <param name="respond">Response callback.</param>
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request));
        }
    }
}
