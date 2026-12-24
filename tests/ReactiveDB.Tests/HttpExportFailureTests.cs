// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks failed data uploads do not publish a manifest.</summary>
public sealed class HttpExportFailureTests
{
    /// <summary>Maximum size accepted by discovery.</summary>
    private const long MaximumBytes = 100;

    /// <summary>Payload retained as an orphan after a simulated failure.</summary>
    private static readonly byte[] Payload = [0x00, 0x01, 0xff];

    /// <summary>Unaccepted data upload statuses cannot publish or discover an export.</summary>
    /// <param name="status">Data upload response status.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.Accepted)]
    [Arguments(HttpStatusCode.MovedPermanently)]
    [Arguments(HttpStatusCode.Redirect)]
    [Arguments(HttpStatusCode.TemporaryRedirect)]
    [Arguments(HttpStatusCode.PermanentRedirect)]
    [Arguments(HttpStatusCode.Conflict)]
    [Arguments(HttpStatusCode.PreconditionFailed)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DataStatusDoesNotPublishManifest(HttpStatusCode status) => VerifyFailureAsync(status, false);

    /// <summary>A transport failure after accepting data leaves no discoverable export.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DataTransportFailureDoesNotPublishManifest() => VerifyFailureAsync(HttpStatusCode.InternalServerError, true);

    /// <summary>Simulates retained data without a published manifest.</summary>
    /// <param name="status">Status returned by the data endpoint.</param>
    /// <param name="transportFailure">Whether the data endpoint instead throws.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyFailureAsync(HttpStatusCode status, bool transportFailure)
    {
        var dataPuts = 0;
        var manifestPuts = 0;
        var manifestGets = 0;
        var dataGets = 0;
        byte[] orphan = [];
        using var handler = new HttpExportHandler((request, bytes) =>
        {
            if (request.Method == HttpMethod.Put && request.RequestUri == HttpExportHandler.Data)
            {
                dataPuts++;
                orphan = bytes;
                if (transportFailure)
                {
                    throw new HttpRequestException("Simulated data transport failure.");
                }

                var response = HttpExportHandler.Created();
                response.StatusCode = status;
                return response;
            }

            if (request.RequestUri == HttpExportHandler.Manifest)
            {
                if (request.Method == HttpMethod.Put)
                {
                    manifestPuts++;
                    return HttpExportHandler.Created();
                }

                manifestGets++;
                return new(HttpStatusCode.NotFound);
            }

            dataGets++;
            return HttpFixture.Full(Payload);
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Payload, writable: false);
        await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Payload.Length,
            CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(dataPuts).IsEqualTo(1);
        await Assert.That(orphan.AsSpan().SequenceEqual(Payload)).IsTrue();
        await Assert.That(manifestPuts).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();

        await Assert.That(async () => await HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            MaximumBytes,
            CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(manifestGets).IsEqualTo(1);
        await Assert.That(manifestPuts).IsEqualTo(0);
        await Assert.That(dataGets).IsEqualTo(0);
    }
}
