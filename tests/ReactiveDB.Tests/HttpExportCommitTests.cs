// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks publication fails safely when the manifest commit request is not completed.</summary>
public sealed class HttpExportCommitTests
{
    /// <summary>Expected data and manifest request count with no retries or cleanup.</summary>
    private const int RequestCount = 2;

    /// <summary>Data object payload.</summary>
    private static readonly byte[] Payload = [1, 2, 3];

    /// <summary>Conflicts, accepted-but-incomplete responses and server failures cannot complete publication.</summary>
    /// <param name="status">Rejected manifest response.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.Conflict)]
    [Arguments(HttpStatusCode.PreconditionFailed)]
    [Arguments(HttpStatusCode.Accepted)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ManifestStatusFailureIsSanitized(HttpStatusCode status) => CheckAsync((_, _) => new HttpResponseMessage(status)
    {
        Content = new StringContent($"{HttpExportHandler.Data} {HttpExportHandler.Manifest}"),
    });

    /// <summary>Timeout and transport exceptions during manifest upload expose neither signed address.</summary>
    /// <param name="kind">Transport failure selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ManifestTransportFailureIsSanitized(int kind) => CheckAsync((_, _) => throw Failure(kind));

    /// <summary>Runs a successful data upload followed by a failed manifest commit.</summary>
    /// <param name="respond">Manifest response or transport failure.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(Func<HttpRequestMessage, byte[], HttpResponseMessage> respond)
    {
        var requests = new List<(HttpMethod Method, Uri? Address)>();
        byte[]? uploaded = null;
        using var handler = new HttpExportHandler((request, body) =>
        {
            requests.Add((request.Method, request.RequestUri));
            if (requests.Count == 1)
            {
                uploaded = body;
                return HttpExportHandler.Created();
            }

            return respond(request, body);
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Payload, false);
        var error = await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Payload.Length,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(error!.InnerException).IsNull();
        await Assert.That(error.Message.Contains("secretData", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("secretManifest", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.Message.Contains("example.invalid", StringComparison.Ordinal)).IsFalse();
        await Assert.That(requests.Count).IsEqualTo(RequestCount);
        await Assert.That(requests[0].Method).IsEqualTo(HttpMethod.Put);
        await Assert.That(requests[0].Address).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(requests[1].Method).IsEqualTo(HttpMethod.Put);
        await Assert.That(requests[1].Address).IsEqualTo(HttpExportHandler.Manifest);
        await Assert.That(uploaded!.AsSpan().SequenceEqual(Payload)).IsTrue();
        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(source.Position).IsEqualTo((long)Payload.Length);
    }

    /// <summary>Builds a private transport failure for the second request.</summary>
    /// <param name="kind">Transport failure selector.</param>
    /// <returns>Exception containing both private URLs.</returns>
    private static Exception Failure(int kind)
    {
        var message = $"{HttpExportHandler.Data} {HttpExportHandler.Manifest}";
        return kind switch
        {
            0 => new HttpRequestException(message),
            1 => new IOException(message),
            _ => new TaskCanceledException(message),
        };
    }
}
