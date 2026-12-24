// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that publication requires one successful, nonreplayable serialization of the data body.</summary>
public sealed class HttpExportReplayTests
{
    /// <summary>Rejects success without consumption and a second attempt to serialize an already consumed source.</summary>
    /// <param name="replay">Whether the handler attempts two content copies instead of consuming none.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidConsumptionNeverPublishesManifest(bool replay)
    {
        var payload = "export-once"u8.ToArray();
        await using var source = new MemoryStream(payload, writable: false);
        using var handler = new ConsumptionHandler(replay);
        using var client = HttpFixture.Client(handler);
        await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            payload.Length,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(handler.DataRequests).IsEqualTo(1);
        await Assert.That(handler.ManifestRequests).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();
        const int replayCopies = 2;
        await Assert.That(handler.CopyAttempts).IsEqualTo(replay ? replayCopies : 0);
        if (replay)
        {
            await Assert.That(handler.FirstCopy.AsSpan().SequenceEqual(payload)).IsTrue();
        }
        else
        {
            await Assert.That(source.Position).IsEqualTo(0L);
        }
    }

    /// <summary>Simulates transport handlers that skip or attempt to replay source serialization.</summary>
    /// <param name="replay">Whether to copy the same content twice.</param>
    [System.Diagnostics.DebuggerDisplay("HTTP export copies={CopyAttempts}")]
    private sealed class ConsumptionHandler(bool replay) : HttpMessageHandler
    {
        /// <summary>Gets the number of data PUT requests.</summary>
        internal int DataRequests { get; private set; }

        /// <summary>Gets the number of manifest PUT requests.</summary>
        internal int ManifestRequests { get; private set; }

        /// <summary>Gets the number of serialization attempts made by this handler.</summary>
        internal int CopyAttempts { get; private set; }

        /// <summary>Gets bytes successfully serialized by the first copy.</summary>
        internal byte[] FirstCopy { get; private set; } = [];

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri == HttpExportHandler.Manifest)
            {
                ManifestRequests++;
                return HttpExportHandler.Created();
            }

            DataRequests++;
            if (!replay)
            {
                return HttpExportHandler.Created();
            }

            await using var first = new MemoryStream();
            CopyAttempts++;
            await request.Content!.CopyToAsync(first, cancellationToken);
            FirstCopy = first.ToArray();
            CopyAttempts++;
            await request.Content.CopyToAsync(Stream.Null, cancellationToken);
            return HttpExportHandler.Created();
        }
    }
}
