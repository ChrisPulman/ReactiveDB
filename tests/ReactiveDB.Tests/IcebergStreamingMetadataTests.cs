// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises named snapshot references from caller-owned streaming metadata.</summary>
public sealed class IcebergStreamingMetadataTests
{
    /// <summary>Reads a named reference from a non-seekable stream without closing it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_NonSeekableStream_SelectsSnapshotAndLeavesStreamOpen()
    {
        const long expectedSnapshotId = 9;
        const int expectedSchemaId = 3;
        await using var source = CompressedMetadata("""
            {"format-version":2,"current-snapshot-id":1,
             "refs":{"release":{"snapshot-id":9,"type":"branch"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"current.avro"},
                          {"snapshot-id":9,"manifest-list":"release.avro","schema-id":3}]}
            """);

        await Assert.That(source.CanSeek).IsFalse();
        var snapshot = await IcebergTable.ReadReferenceAsync(source, "release", CancellationToken.None);

        await Assert.That(snapshot).IsNotNull();
        await Assert.That(snapshot!.SnapshotId).IsEqualTo(expectedSnapshotId);
        await Assert.That(snapshot.ManifestList).IsEqualTo("release.avro");
        await Assert.That(snapshot.SchemaId).IsEqualTo(expectedSchemaId);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Leaves the caller's non-seekable stream open when JSON parsing fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_InvalidJson_LeavesStreamOpen()
    {
        await using var source = CompressedMetadata("{\"format-version\":");

        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(source, "release", CancellationToken.None)).Throws<JsonException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Creates a non-seekable decompression stream containing JSON metadata.</summary>
    /// <param name="json">Metadata text.</param>
    /// <returns>Caller-owned decompression stream.</returns>
    private static GZipStream CompressedMetadata(string json)
    {
        var compressed = new MemoryStream();
        using (var writer = new GZipStream(compressed, CompressionMode.Compress, leaveOpen: true))
        {
            writer.Write(Encoding.UTF8.GetBytes(json));
        }

        compressed.Position = 0;
        return new(compressed, CompressionMode.Decompress);
    }
}
