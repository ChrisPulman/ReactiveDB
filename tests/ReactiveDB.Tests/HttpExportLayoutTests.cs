// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks the published manifest against an independently constructed wire layout.</summary>
public sealed class HttpExportLayoutTests
{
    /// <summary>The unsigned data address whose UTF-8 bytes are hashed.</summary>
    private const string DataPath = "https://example.invalid/export/data";

    /// <summary>The strong entity tag returned by the test transport.</summary>
    private const string EntityTag = "\"v1\"";

    /// <summary>Length with a distinct byte in each little-endian position.</summary>
    private const long DistinctLength = 0x0102030405060708L;

    /// <summary>Length of the uploaded body.</summary>
    private const int BodyLength = 258;

    /// <summary>Offset of the encoded length after the magic.</summary>
    private const int LengthOffset = 8;

    /// <summary>Offset of the SHA-256 digest.</summary>
    private const int HashOffset = 16;

    /// <summary>Offset of the entity tag after the digest.</summary>
    private const int TagOffset = 48;

    /// <summary>Number of publication requests.</summary>
    private const int RequestCount = 2;

    /// <summary>Checks magic, all length bytes, digest, tag and omission of signed queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LayoutUsesLittleEndianAndExcludesQuery()
    {
        var first = new Uri($"{DataPath}?sig=secretData");
        var second = new Uri($"{DataPath}?sig=anotherSecret");
        var tag = new EntityTagHeaderValue(EntityTag);
        var expected = ExpectedManifest(DistinctLength);
        byte[] encodedLength = [8, 7, 6, 5, 4, 3, 2, 1];
        var firstManifest = HttpObject.CreateManifest(first, DistinctLength, tag);
        var secondManifest = HttpObject.CreateManifest(second, DistinctLength, tag);

        await Assert.That(expected.AsSpan(LengthOffset, sizeof(long)).SequenceEqual(encodedLength)).IsTrue();
        await Assert.That(firstManifest.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(secondManifest.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that the actual manifest upload has the independently expected bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishWritesExpectedManifest()
    {
        var requests = 0;
        byte[]? manifest = null;
        using var handler = new HttpExportHandler((_, bytes) =>
        {
            requests++;
            if (requests == RequestCount)
            {
                manifest = bytes;
            }

            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(new byte[BodyLength], false);

        await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, BodyLength, CancellationToken.None);

        await Assert.That(requests).IsEqualTo(RequestCount);
        await Assert.That(manifest).IsNotNull();
        await Assert.That(manifest!.AsSpan().SequenceEqual(ExpectedManifest(BodyLength))).IsTrue();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Builds the specified wire format without calling the implementation.</summary>
    /// <param name="length">Declared data length.</param>
    /// <returns>Expected manifest bytes.</returns>
    private static byte[] ExpectedManifest(long length)
    {
        var tag = "\"v1\""u8;
        var expected = new byte[TagOffset + tag.Length];
        "RDBEX01\n"u8.CopyTo(expected);
        BinaryPrimitives.WriteInt64LittleEndian(expected.AsSpan(LengthOffset, sizeof(long)), length);
        SHA256.HashData("https://example.invalid/export/data"u8).CopyTo(expected, HashOffset);
        tag.CopyTo(expected.AsSpan(TagOffset));
        return expected;
    }
}
