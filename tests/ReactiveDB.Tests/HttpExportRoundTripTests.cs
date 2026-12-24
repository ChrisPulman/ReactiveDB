// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks publication and pinned reopening of an HTTP object.</summary>
public sealed class HttpExportRoundTripTests
{
    /// <summary>Length of the published payload.</summary>
    private const int PayloadLength = 4;

    /// <summary>First byte of the requested data range.</summary>
    private const int ReadOffset = 1;

    /// <summary>Length of the requested data range.</summary>
    private const int ReadLength = 2;

    /// <summary>Maximum permitted object length.</summary>
    private const int MaximumLength = 100;

    /// <summary>Request number of the manifest PUT.</summary>
    private const int ManifestPut = 2;

    /// <summary>Request number of the manifest GET.</summary>
    private const int ManifestGet = 3;

    /// <summary>Request number of the data probe.</summary>
    private const int DataProbe = 4;

    /// <summary>Request number of the range read.</summary>
    private const int DataRead = 5;

    /// <summary>Required content encoding for reads.</summary>
    private const string Identity = "identity";

    /// <summary>Offset of the manifest length field.</summary>
    private const int LengthOffset = 8;

    /// <summary>Offset of the manifest data-address digest.</summary>
    private const int DigestOffset = 16;

    /// <summary>Offset of the manifest entity tag.</summary>
    private const int TagOffset = 48;

    /// <summary>Publishes exact bytes, then fetches the manifest and version-pinned data ranges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishAndOpenUsePinnedRangesWithoutLeakingSignedUrls()
    {
        List<(HttpMethod Method, Uri? Address, long? Length, string? Type, string NoneMatch, string Match, string? Range, string Encoding, byte[] Body)> requests = [];
        byte[]? manifest = null;
        using var handler = new HttpExportHandler((request, body) =>
        {
            requests.Add((request.Method, request.RequestUri, request.Content?.Headers.ContentLength, request.Content?.Headers.ContentType?.MediaType,
                request.Headers.IfNoneMatch.ToString(), request.Headers.IfMatch.ToString(), request.Headers.Range?.ToString(), request.Headers.AcceptEncoding.ToString(), body));
            if (requests.Count == ManifestPut)
            {
                manifest = body;
                return HttpExportHandler.Created();
            }

            return requests.Count switch
            {
                1 => HttpExportHandler.Created(),
                ManifestGet => HttpFixture.Full(manifest!),
                DataProbe => HttpFixture.Partial(0, PayloadLength, "a"u8.ToArray()),
                DataRead => HttpFixture.Partial(ReadOffset, PayloadLength, "bc"u8.ToArray()),
                _ => throw new InvalidOperationException("Unexpected HTTP request."),
            };
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream("!abcd"u8.ToArray());
        source.Position = ReadOffset;
        await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, PayloadLength, CancellationToken.None);
        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(source.Position).IsEqualTo(source.Length);
        var opened = await HttpObject.OpenPublishedAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, MaximumLength, CancellationToken.None);
        await Assert.That(opened.Length).IsEqualTo((long)PayloadLength);
        var result = new byte[ReadLength];
        await Assert.That(await opened.ReadAsync(ReadOffset, result, CancellationToken.None)).IsEqualTo(ReadLength);
        await Assert.That(result.AsSpan().SequenceEqual("bc"u8)).IsTrue();
        await Assert.That(requests.Count).IsEqualTo(DataRead);

        await AssertRequestsAsync(requests);
        await AssertManifestAsync(requests[1].Body);
    }

    /// <summary>Checks the methods, destinations, lengths and conditional headers.</summary>
    /// <param name="requests">Captured requests in order.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRequestsAsync(
        List<(HttpMethod Method, Uri? Address, long? Length, string? Type, string NoneMatch, string Match, string? Range, string Encoding, byte[] Body)> requests)
    {
        await Assert.That(requests[0].Method).IsEqualTo(HttpMethod.Put);
        await Assert.That(requests[0].Address).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(requests[0].Length).IsEqualTo((long)PayloadLength);
        await Assert.That(requests[0].Type).IsEqualTo("application/octet-stream");
        await Assert.That(requests[0].NoneMatch).IsEqualTo("*");
        await Assert.That(requests[0].Body.AsSpan().SequenceEqual("abcd"u8)).IsTrue();
        await Assert.That(requests[1].Method).IsEqualTo(HttpMethod.Put);
        await Assert.That(requests[1].Address).IsEqualTo(HttpExportHandler.Manifest);
        await Assert.That(requests[1].Length).IsEqualTo((long)requests[1].Body.Length);
        await Assert.That(requests[1].Type).IsEqualTo("application/octet-stream");
        await Assert.That(requests[1].NoneMatch).IsEqualTo("*");
        await Assert.That(requests[2].Method).IsEqualTo(HttpMethod.Get);
        await Assert.That(requests[2].Address).IsEqualTo(HttpExportHandler.Manifest);
        await Assert.That(requests[2].Range).IsNull();
        await Assert.That(requests[2].Encoding).IsEqualTo(Identity);
        await Assert.That(requests[3].Method).IsEqualTo(HttpMethod.Get);
        await Assert.That(requests[3].Address).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(requests[3].Range).IsEqualTo("bytes=0-0");
        await Assert.That(requests[3].Match).IsEqualTo("\"v1\"");
        await Assert.That(requests[3].Encoding).IsEqualTo(Identity);
        await Assert.That(requests[4].Method).IsEqualTo(HttpMethod.Get);
        await Assert.That(requests[4].Address).IsEqualTo(HttpExportHandler.Data);
        await Assert.That(requests[4].Range).IsEqualTo("bytes=1-2");
        await Assert.That(requests[4].Match).IsEqualTo("\"v1\"");
        await Assert.That(requests[4].Encoding).IsEqualTo(Identity);
    }

    /// <summary>Checks the manifest fields and ensures signed query values are absent.</summary>
    /// <param name="bytes">Published manifest bytes.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertManifestAsync(byte[] bytes)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(HttpExportHandler.Data.GetLeftPart(UriPartial.Path)));
        await Assert.That(bytes.AsSpan(0, LengthOffset).SequenceEqual("RDBEX01\n"u8)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(LengthOffset))).IsEqualTo((long)PayloadLength);
        await Assert.That(CryptographicOperations.FixedTimeEquals(bytes.AsSpan(DigestOffset, digest.Length), digest)).IsTrue();
        await Assert.That(bytes.AsSpan(TagOffset).SequenceEqual("\"v1\""u8)).IsTrue();
        var manifestText = Encoding.UTF8.GetString(bytes);
        await Assert.That(manifestText.Contains("secretData", StringComparison.Ordinal)).IsFalse();
        await Assert.That(manifestText.Contains("secretManifest", StringComparison.Ordinal)).IsFalse();
    }
}
