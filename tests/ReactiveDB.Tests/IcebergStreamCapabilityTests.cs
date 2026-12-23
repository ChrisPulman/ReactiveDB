// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks data stream requirements during Iceberg reads.</summary>
public sealed class IcebergStreamCapabilityTests
{
    /// <summary>Column shared by the two data formats.</summary>
    private const string ValueColumn = "v";

    /// <summary>Resolver key for the data file.</summary>
    private const string DataPath = "data.bin";

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 2;

    /// <summary>Exercises seekable ORC followed by Avro in the same snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsOrcAndAvro()
    {
        const int expectedCount = RowCount * 2;
        var avro = await IcebergMixedFixture.AvroAsync(AvroCodec.Snappy);
        var files = await IcebergMixedFixture.FilesAsync(("one.avro", "Orc", IcebergOrcFixture.Data(), RowCount), ("two.orc", "avro", avro, RowCount));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        for (var i = 0; i < expectedCount; i++)
        {
            await Assert.That(rows[i][ValueColumn]).IsEqualTo((i % RowCount) + 1);
        }
    }

    /// <summary>Avro accepts a forward-only data stream while ORC requires seeking.</summary>
    /// <param name="avro">Whether the manifest declares an Avro file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ForwardOnlyDataStream(bool avro)
    {
        var payload = avro ? await IcebergMixedFixture.AvroAsync(AvroCodec.None) : IcebergOrcFixture.Data();
        var files = await IcebergMixedFixture.FilesAsync((DataPath, avro ? "AVRO" : "ORC", payload, RowCount));
        var compressed = await CompressAsync(payload);
        Stream? dataStream = null;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (path == DataPath)
            {
                dataStream = new DeflateStream(new MemoryStream(compressed, writable: false), CompressionMode.Decompress);
                return ValueTask.FromResult(dataStream);
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        if (avro)
        {
            var rows = await IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            await Assert.That(rows[0][ValueColumn]).IsEqualTo(1);
            await Assert.That(rows[1][ValueColumn]).IsEqualTo(RowCount);
        }
        else
        {
            await Assert.That(async () => await IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync())
                .Throws<NotSupportedException>();
        }

        await Assert.That(dataStream).IsNotNull();
        await Assert.That(dataStream!.CanSeek).IsFalse();
        await Assert.That(dataStream.CanRead).IsFalse();
    }

    /// <summary>Encodes bytes for a forward-only decompression stream.</summary>
    /// <param name="payload">Uncompressed file contents.</param>
    /// <returns>Compressed bytes.</returns>
    private static async Task<byte[]> CompressAsync(byte[] payload)
    {
        await using var output = new MemoryStream();
        await using (var encoder = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            await encoder.WriteAsync(payload);
        }

        return output.ToArray();
    }
}
