// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB.Tests;

/// <summary>Checks buffered published-object reads and query-independent manifest binding.</summary>
public sealed class HttpExportBufferedTests
{
    /// <summary>Opens a valid publication through a rotated signed query without further buffered requests.</summary>
    /// <param name="empty">Whether the data response is an empty-object range rejection.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BufferedPublicationIgnoresQueryRotation(bool empty)
    {
        const byte second = 2;
        const byte third = 3;
        byte[] payload = empty ? [] : [1, second, third];
        var tag = new EntityTagHeaderValue("\"v1\"");
        var manifest = HttpObject.CreateManifest(HttpExportHandler.Data, payload.Length, tag);
        var rotated = new UriBuilder(HttpExportHandler.Data) { Query = "sig=rotated" }.Uri;
        var requests = 0;
        var pinned = false;
        using var handler = new HttpExportHandler((request, _) =>
        {
            requests++;
            if (request.RequestUri!.AbsolutePath == HttpExportHandler.Manifest.AbsolutePath)
            {
                return HttpFixture.Full(manifest);
            }

            pinned = request.Headers.IfMatch.Contains(tag);
            if (!empty)
            {
                var full = HttpFixture.Full(payload);
                full.Headers.ETag = tag;
                return full;
            }

            var response = new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable) { Content = new ByteArrayContent([]) };
            response.Headers.ETag = tag;
            response.Content.Headers.ContentRange = new(0);
            return response;
        });
        using var client = HttpFixture.Client(handler);
        const long maximum = 100;
        var source = await HttpObject.OpenPublishedAsync(client, rotated, HttpExportHandler.Manifest, maximum, CancellationToken.None);
        await Assert.That(source.Length).IsEqualTo((long)payload.Length);
        await Assert.That(pinned).IsTrue();
        const int expectedRequests = 2;
        await Assert.That(requests).IsEqualTo(expectedRequests);
        var actual = new byte[payload.Length];
        await Assert.That(await source.ReadAsync(0, actual, CancellationToken.None)).IsEqualTo(payload.Length);
        await Assert.That(actual.AsSpan().SequenceEqual(payload)).IsTrue();
        await Assert.That(await source.ReadAsync(source.Length, actual, CancellationToken.None)).IsEqualTo(0);
        await using var stream = source.OpenRead();
        _ = stream.Seek(0, SeekOrigin.Begin);
        await Assert.That(await stream.ReadAsync(actual.AsMemory(), CancellationToken.None)).IsEqualTo(payload.Length);
        await Assert.That(actual.AsSpan().SequenceEqual(payload)).IsTrue();
        await Assert.That(requests).IsEqualTo(expectedRequests);
    }
}
