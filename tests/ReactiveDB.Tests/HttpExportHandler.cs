// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Consumes request bodies before invoking an HTTP export test callback.</summary>
/// <param name="respond">Produces a response from a request and its consumed body.</param>
internal sealed class HttpExportHandler(Func<HttpRequestMessage, byte[], HttpResponseMessage> respond) : HttpMessageHandler
{
    /// <summary>Gets the test data address.</summary>
    internal static Uri Data { get; } = new("https://example.invalid/export/data?sig=secretData");

    /// <summary>Gets the test manifest address.</summary>
    internal static Uri Manifest { get; } = new("https://example.invalid/export/manifest?sig=secretManifest");

    /// <summary>Creates a successful data upload response with a strong entity tag.</summary>
    /// <returns>A created response.</returns>
    internal static HttpResponseMessage Created()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Created);
        response.Headers.ETag = new("\"v1\"");
        return response;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bytes = request.Content is { } content
            ? await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)
            : [];
        cancellationToken.ThrowIfCancellationRequested();
        return respond(request, bytes);
    }
}
