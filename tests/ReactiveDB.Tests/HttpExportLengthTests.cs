// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact source length and ownership during HTTP export.</summary>
public sealed class HttpExportLengthTests
{
    /// <summary>Declared length below the three bytes remaining in the source.</summary>
    private const long TooShort = 2;

    /// <summary>Declared length above the three bytes remaining in the source.</summary>
    private const long TooLong = 4;

    /// <summary>Successful publication writes data and then manifest.</summary>
    private const int RequestCount = 2;

    /// <summary>Prefix byte before the selected source position.</summary>
    private const byte Prefix = (byte)'Z';

    /// <summary>Length mismatch in either direction cannot publish a manifest.</summary>
    /// <param name="length">Length declared by the caller.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TooShort)]
    [Arguments(TooLong)]
    public async Task RejectsShorterAndLongerSources(long length)
    {
        await using var source = new MemoryStream("Zabc"u8.ToArray(), writable: false);
        source.Position = 1;
        await AssertUnpublishedAsync(source, length);
    }

    /// <summary>Zero length rejects a source with a remaining byte.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNonemptySourceForZeroLength()
    {
        await using var source = new MemoryStream([Prefix], writable: false);
        await AssertUnpublishedAsync(source, 0);
    }

    /// <summary>A zero-length source at its current position publishes an empty object and remains open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishesZeroLengthFromCurrentPosition()
    {
        var requests = new List<Uri>();
        var dataLength = -1;
        using var handler = new HttpExportHandler((request, bytes) =>
        {
            requests.Add(request.RequestUri!);
            if (request.RequestUri == HttpExportHandler.Data)
            {
                dataLength = bytes.Length;
            }

            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream([Prefix], writable: false);
        source.Position = source.Length;
        await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, 0, CancellationToken.None);
        await Assert.That(dataLength).IsEqualTo(0);
        await Assert.That(requests.Count).IsEqualTo(RequestCount);
        await Assert.That(requests[0]).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(requests[1]).IsEqualTo(HttpExportHandler.Manifest);
        await AssertSourceOpenAsync(source);
    }

    /// <summary>Asserts that a length mismatch fails without sending the manifest.</summary>
    /// <param name="source">Caller-owned input at its selected starting position.</param>
    /// <param name="length">Declared payload length.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertUnpublishedAsync(MemoryStream source, long length)
    {
        var manifestRequests = 0;
        using var handler = new HttpExportHandler((request, _) =>
        {
            if (request.RequestUri == HttpExportHandler.Manifest)
            {
                manifestRequests++;
            }

            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await Assert.That(async () => await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, length, CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(manifestRequests).IsEqualTo(0);
        await AssertSourceOpenAsync(source);
    }

    /// <summary>Confirms that the source remains available to its caller.</summary>
    /// <param name="source">Original input stream.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertSourceOpenAsync(MemoryStream source)
    {
        await Assert.That(source.CanRead).IsTrue();
        source.Position = 0;
        await Assert.That(source.ReadByte()).IsEqualTo((int)Prefix);
    }
}
