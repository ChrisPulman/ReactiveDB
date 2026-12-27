// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Http.Headers;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation at the publication and discovery boundaries.</summary>
public sealed class HttpExportCancellationTests
{
    /// <summary>Maximum accepted object size.</summary>
    private const long MaximumBytes = 100;

    /// <summary>A valid strong entity tag for the data object.</summary>
    private const string StrongTag = "\"v1\"";

    /// <summary>Payload to publish.</summary>
    private static readonly byte[] Payload = [1, 2, 3, 4];

    /// <summary>Does not send a data request or consume the source when publishing is pre-canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledPublishDoesNotSend()
    {
        var requests = 0;
        using var handler = new HttpExportHandler((_, _) =>
        {
            requests++;
            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Payload);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Payload.Length,
            cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(0);
        await Assert.That(source.Position).IsEqualTo(0L);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Does not request a manifest when opening a publication is pre-canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledOpenDoesNotSend()
    {
        var requests = 0;
        using var handler = new HttpExportHandler((_, _) =>
        {
            requests++;
            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(async () => await HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            MaximumBytes,
            cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Does not publish a manifest when cancellation follows acceptance of the data body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelAfterDataAcceptedDoesNotPublishManifest()
    {
        var requests = 0;
        byte[]? accepted = null;
        Uri? address = null;
        HttpMethod? method = null;
        using var cancellation = new CancellationTokenSource();
        using var handler = new HttpExportHandler((request, body) =>
        {
            requests++;
            accepted = body;
            address = request.RequestUri;
            method = request.Method;
            cancellation.Cancel();
            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Payload);

        await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Payload.Length,
            cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(address).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(method).IsEqualTo(HttpMethod.Put);
        await Assert.That(accepted).IsNotNull();
        await Assert.That(accepted!.AsSpan().SequenceEqual(Payload)).IsTrue();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Cancellation after metadata publication starts preserves acknowledgement ambiguity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelDuringManifestReportsUnknownOutcome()
    {
        const int expectedRequests = 2;
        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        using var handler = new HttpExportHandler((_, _) =>
        {
            requests++;
            if (requests == 1)
            {
                return HttpExportHandler.Created();
            }

            cancellation.Cancel();
            throw new TaskCanceledException("secretManifest");
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Payload);
        var error = await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Payload.Length,
            cancellation.Token)).Throws<InvalidDataException>();
        await Assert.That(error!.Message.Contains("outcome is unknown", StringComparison.Ordinal)).IsTrue();
        await Assert.That(error.Message.Contains("secretManifest", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(requests).IsEqualTo(expectedRequests);
    }

    /// <summary>Does not probe the data object when cancellation follows the manifest GET.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelAfterManifestGetDoesNotProbe()
    {
        var requests = 0;
        Uri? address = null;
        HttpMethod? method = null;
        using var cancellation = new CancellationTokenSource();
        var manifest = HttpObject.CreateManifest(HttpExportHandler.Data, Payload.Length, EntityTagHeaderValue.Parse(StrongTag));
        using var handler = new HttpExportHandler((request, _) =>
        {
            requests++;
            address = request.RequestUri;
            method = request.Method;
            cancellation.Cancel();
            return HttpFixture.Full(manifest);
        });
        using var client = HttpFixture.Client(handler);

        await Assert.That(async () => await HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            MaximumBytes,
            cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(address).IsEqualTo(HttpExportHandler.Manifest);
        await Assert.That(method).IsEqualTo(HttpMethod.Get);
    }
}
