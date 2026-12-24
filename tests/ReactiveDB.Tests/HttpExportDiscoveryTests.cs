// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks manifest discovery rejects protocol failures before touching the published data object.</summary>
public sealed class HttpExportDiscoveryTests
{
    /// <summary>The published data size and accepted bound.</summary>
    private const long Length = 1;

    /// <summary>The private transport and response detail.</summary>
    private const string Secret = "discovery-private-detail";

    /// <summary>Manifest discovery accepts only a complete successful GET response and never follows redirects.</summary>
    /// <param name="status">Rejected manifest response status.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.PartialContent)]
    [Arguments(HttpStatusCode.MovedPermanently)]
    [Arguments(HttpStatusCode.Found)]
    [Arguments(HttpStatusCode.TemporaryRedirect)]
    [Arguments(HttpStatusCode.PermanentRedirect)]
    [Arguments(HttpStatusCode.NotFound)]
    public async Task InvalidManifestStatus(HttpStatusCode status) =>
        _ = await AssertDiscoveryFailureAsync((_, _) =>
        {
            var response = ManifestResponse(status);
            response.Headers.Location = HttpExportHandler.Data;
            return response;
        });

    /// <summary>Content ranges and nonidentity encodings are invalid even when the response contains a valid manifest.</summary>
    /// <param name="encoded">Whether to add an encoding instead of a content range.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidManifestRepresentation(bool encoded) =>
        _ = await AssertDiscoveryFailureAsync((_, _) =>
        {
            var response = ManifestResponse(HttpStatusCode.OK);
            if (encoded)
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }
            else
            {
                response.Content.Headers.ContentRange = new(0, 0, Length);
            }

            return response;
        });

    /// <summary>A transport exception containing both signed addresses is sanitized without attempting data discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransportFailureIsRedacted()
    {
        var error = await AssertDiscoveryFailureAsync(static (_, _) =>
            throw new HttpRequestException($"{Secret}: {HttpExportHandler.Manifest} {HttpExportHandler.Data}"));
        await Assert.That(error.Message.Contains("secretData", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("secretManifest", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("example.invalid", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Produces an otherwise valid binary manifest in a configurable response.</summary>
    /// <param name="status">HTTP response status.</param>
    /// <returns>The response with valid manifest bytes and private reason text.</returns>
    private static HttpResponseMessage ManifestResponse(HttpStatusCode status)
    {
        var bytes = HttpObject.CreateManifest(HttpExportHandler.Data, Length, new("\"v1\""));
        return new(status) { Content = new ByteArrayContent(bytes), ReasonPhrase = Secret };
    }

    /// <summary>Checks one failed manifest GET and verifies there were no requests for data or other resources.</summary>
    /// <param name="respond">The failing manifest response or transport callback.</param>
    /// <returns>The sanitized public exception.</returns>
    private static async Task<InvalidDataException> AssertDiscoveryFailureAsync(Func<HttpRequestMessage, byte[], HttpResponseMessage> respond)
    {
        var requests = 0;
        var dataRequests = 0;
        Uri? address = null;
        HttpMethod? method = null;
        string? range = null;
        var bodyLength = -1;
        using var handler = new HttpExportHandler((request, body) =>
        {
            requests++;
            if (request.RequestUri == HttpExportHandler.Data)
            {
                dataRequests++;
            }

            address = request.RequestUri;
            method = request.Method;
            range = request.Headers.Range?.ToString();
            bodyLength = body.Length;
            return respond(request, body);
        });
        using var client = HttpFixture.Client(handler);
        var error = await Assert.That(async () => await HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            Length,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(dataRequests).IsEqualTo(0);
        await Assert.That(address).IsEqualTo(HttpExportHandler.Manifest);
        await Assert.That(method).IsEqualTo(HttpMethod.Get);
        await Assert.That(range).IsNull();
        await Assert.That(bodyLength).IsEqualTo(0);
        var failure = error!;
        await Assert.That(failure.InnerException).IsNull();
        await Assert.That(failure.Message.Contains(Secret, StringComparison.Ordinal)).IsFalse();
        return failure;
    }
}
