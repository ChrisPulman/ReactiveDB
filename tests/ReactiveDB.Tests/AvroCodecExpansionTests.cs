// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded Zstandard expansion independently of record decoding.</summary>
public sealed class AvroCodecExpansionTests
{
    /// <summary>Maximum decoded bytes allowed in an Avro block.</summary>
    private const int MaximumDecodedBytes = 64 * 1024 * 1024;

    /// <summary>Decoded size of each compact run-length block.</summary>
    private const int RunLength = 128 * 1024;

    /// <summary>Length of an Avro synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Varint continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>Varint payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Varint payload width.</summary>
    private const int PayloadBits = 7;

    /// <summary>Zstandard run-length block type flag.</summary>
    private const int RunLengthBlockFlag = 2;

    /// <summary>Number of schema and codec metadata entries.</summary>
    private const int MetadataEntries = 2;

    /// <summary>Rejects a tiny frame expanding beyond the decoded block limit.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Zstandard_RejectsExpansionBeyondLimit()
    {
        await using var compressed = new MemoryStream();

        // Unknown content size and a 128 KiB window force incremental limit enforcement.
        compressed.Write([0x28, 0xb5, 0x2f, 0xfd, 0x00, 0x38]);
        const int blockCount = (MaximumDecodedBytes / RunLength) + 1;
        for (var index = 0; index < blockCount; index++)
        {
            var header = (RunLength << 3) | RunLengthBlockFlag | (index == blockCount - 1 ? 1 : 0);
            compressed.WriteByte((byte)header);
            compressed.WriteByte((byte)(header >> 8));
            compressed.WriteByte((byte)(header >> 16));
            compressed.WriteByte(0);
        }

        await using var container = Container(compressed.ToArray());
        await Assert.That(async () => await AvroFile.ReadAsync(container).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a complete empty frame for a zero-byte null record.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Zstandard_AcceptsEmptyFrame()
    {
        await using var container = Container([0x28, 0xb5, 0x2f, 0xfd, 0x20, 0x00, 0x01, 0x00, 0x00]);
        var rows = await AvroFile.ReadAsync(container).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsNull();
    }

    /// <summary>Requires a frame even when the record itself occupies no bytes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Zstandard_RejectsAbsentFrame()
    {
        await using var container = Container([]);
        await Assert.That(async () => await AvroFile.ReadAsync(container).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Creates a Zstandard container with one null field record.</summary>
    /// <param name="payload">Compressed block bytes.</param>
    /// <returns>Container positioned for reading.</returns>
    private static MemoryStream Container(ReadOnlySpan<byte> payload)
    {
        var stream = new MemoryStream();
        stream.Write("Obj\u0001"u8);
        WriteLong(stream, MetadataEntries);
        WriteBytes(stream, "avro.schema"u8);
        WriteBytes(stream, """{"type":"record","name":"r","fields":[{"name":"v","type":"null"}]}"""u8);
        WriteBytes(stream, "avro.codec"u8);
        WriteBytes(stream, "zstandard"u8);
        WriteLong(stream, 0);
        stream.Write(new byte[SyncLength]);
        WriteLong(stream, 1);
        WriteBytes(stream, payload);
        stream.Write(new byte[SyncLength]);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes length-prefixed bytes.</summary>
    /// <param name="stream">Destination stream.</param>
    /// <param name="value">Bytes to encode.</param>
    private static void WriteBytes(Stream stream, ReadOnlySpan<byte> value)
    {
        WriteLong(stream, value.Length);
        stream.Write(value);
    }

    /// <summary>Writes a zigzag variable-length integer.</summary>
    /// <param name="stream">Destination stream.</param>
    /// <param name="value">Integer to encode.</param>
    private static void WriteLong(Stream stream, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= Continuation)
        {
            stream.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= PayloadBits;
        }

        stream.WriteByte((byte)encoded);
    }
}
