// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent Snappy object-container blocks through the public Avro reader.</summary>
public sealed class AvroCodecSnappyTests
{
    /// <summary>Number of metadata entries.</summary>
    private const int MetadataCount = 2;

    /// <summary>Container synchronization marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>Base-128 continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>Base-128 payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Base-128 payload width.</summary>
    private const int PayloadBits = 7;

    /// <summary>Snappy literal for Avro string hello, followed by its big-endian CRC-32.</summary>
    private static readonly byte[] LiteralBlock = [0x06, 0x14, 0x0a, 0x68, 0x65, 0x6c, 0x6c, 0x6f, 0xe0, 0x6b, 0xd3, 0x5e];

    /// <summary>Literal and overlapping copy encoding Avro string aaaaaaaa, with its CRC-32.</summary>
    private static readonly byte[] CopyBlock = [0x09, 0x04, 0x10, 0x61, 0x1a, 0x01, 0x00, 0x90, 0x6f, 0x09, 0xf0];

    /// <summary>Gets the schema for one string field encoded in each record.</summary>
    private static ReadOnlySpan<byte> Schema => """{"type":"record","name":"Row","fields":[{"name":"value","type":"string"}]}"""u8;

    /// <summary>Reads a block whose data is an independently encoded literal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsLiteralBlock()
    {
        await using var stream = Container(LiteralBlock);
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo("hello");
    }

    /// <summary>Reads an overlapping Snappy copy from a previously decoded byte.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsCopyBlock()
    {
        await using var stream = Container(CopyBlock);
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo("aaaaaaaa");
    }

    /// <summary>Rejects a corrupt big-endian CRC even when the compressed data is valid.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCorruptChecksum()
    {
        var block = (byte[])LiteralBlock.Clone();
        block[^1] ^= 1;
        await using var stream = Container(block);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compressed block shorter than the four-byte checksum trailer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncatedChecksum()
    {
        byte[] block = [0x06, 0x14, 0x0a];
        await using var stream = Container(block);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a Snappy decoded length beyond the Avro block limit before allocation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedDecodedLength()
    {
        byte[] block = [0x81, 0x80, 0x80, 0x20, 0x00, 0x00, 0x00, 0x00];
        await using var stream = Container(block);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a container around pre-encoded Snappy bytes without using the Avro writer.</summary>
    /// <param name="block">Compressed bytes and checksum.</param>
    /// <returns>A stream positioned at the beginning.</returns>
    private static MemoryStream Container(byte[] block)
    {
        var stream = new MemoryStream();
        stream.Write("Obj\u0001"u8);
        WriteLong(stream, MetadataCount);
        WriteBytes(stream, "avro.schema"u8);
        WriteBytes(stream, Schema);
        WriteBytes(stream, "avro.codec"u8);
        WriteBytes(stream, "snappy"u8);
        WriteLong(stream, 0);
        var sync = new byte[SyncLength];
        stream.Write(sync);
        WriteLong(stream, 1);
        WriteBytes(stream, block);
        stream.Write(sync);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes a length-prefixed byte sequence.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="bytes">Value.</param>
    private static void WriteBytes(Stream stream, ReadOnlySpan<byte> bytes)
    {
        WriteLong(stream, bytes.Length);
        stream.Write(bytes);
    }

    /// <summary>Writes a zigzag-encoded Avro long.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Value.</param>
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
