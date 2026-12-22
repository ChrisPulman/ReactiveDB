// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks independently encoded Snappy backreferences through the public Avro reader.</summary>
public sealed class AvroCodecSnappyCopyTests
{
    /// <summary>Metadata entries in the container header.</summary>
    private const int MetadataCount = 2;

    /// <summary>Bits per checksum byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Variable integer continuation flag.</summary>
    private const uint Continuation = 128;

    /// <summary>Variable integer payload mask.</summary>
    private const uint PayloadMask = 127;

    /// <summary>Variable integer payload width.</summary>
    private const int PayloadBits = 7;

    /// <summary>Decoded integer record count.</summary>
    private const int RecordCount = 6;

    /// <summary>Avro synchronization marker size.</summary>
    private const int SyncLength = 16;

    /// <summary>Reflected IEEE checksum polynomial.</summary>
    private const uint Polynomial = 0xedb88320;

    /// <summary>Checks one, two and four byte copy offsets and overlapping expansion.</summary>
    /// <param name="raw">Independent raw Snappy bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(new byte[] { 6, 4, 0, 0, 1, 2 })]
    [Arguments(new byte[] { 6, 4, 0, 0, 14, 2, 0 })]
    [Arguments(new byte[] { 6, 4, 0, 0, 15, 2, 0, 0, 0 })]
    [Arguments(new byte[] { 6, 0, 0, 18, 1, 0 })]
    public async Task CopyTagsDecodeRecords(byte[] raw)
    {
        await using var stream = Open(raw);
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        foreach (var row in rows)
        {
            await Assert.That(row["v"]).IsEqualTo(0);
        }
    }

    /// <summary>Rejects truncated headers, invalid offsets, output overruns and short output.</summary>
    /// <param name="raw">Malformed raw block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(new byte[] { })]
    [Arguments(new byte[] { 128 })]
    [Arguments(new byte[] { 128, 128, 128, 128, 16 })]
    [Arguments(new byte[] { 1, 1 })]
    [Arguments(new byte[] { 1, 2, 0 })]
    [Arguments(new byte[] { 1, 3, 0, 0, 0 })]
    [Arguments(new byte[] { 6, 0, 0, 1, 0 })]
    [Arguments(new byte[] { 6, 0, 0, 1, 2 })]
    [Arguments(new byte[] { 2, 0, 0, 1, 1 })]
    [Arguments(new byte[] { 2, 0, 0 })]
    [Arguments(new byte[] { 1, 4, 0, 0 })]
    [Arguments(new byte[] { 2, 4, 0 })]
    [Arguments(new byte[] { 2, 240 })]
    public async Task MalformedCopiesAreRejected(byte[] raw)
    {
        await using var stream = Open(raw);
        var failure = await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(failure!.InnerException).IsTypeOf<FormatException>();
    }

    /// <summary>Builds a single-block Snappy OCF with a checksum of six zero integer datums.</summary>
    /// <param name="raw">Raw compressed payload.</param>
    /// <returns>Container positioned at its beginning.</returns>
    private static MemoryStream Open(byte[] raw)
    {
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, MetadataCount);
        WriteBytes(output, "avro.schema"u8);
        WriteBytes(output, "{\"type\":\"record\",\"name\":\"r\",\"fields\":[{\"name\":\"v\",\"type\":\"int\"}]}"u8);
        WriteBytes(output, "avro.codec"u8);
        WriteBytes(output, "snappy"u8);
        WriteLong(output, 0);
        output.Write(new byte[SyncLength]);
        WriteLong(output, RecordCount);
        WriteLong(output, raw.Length + sizeof(uint));
        output.Write(raw);
        var crc = uint.MaxValue;
        for (var index = 0; index < RecordCount; index++)
        {
            for (var bit = 0; bit < ByteBits; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : Polynomial);
            }
        }

        Span<byte> checksum = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(checksum, ~crc);
        output.Write(checksum);
        output.Write(new byte[SyncLength]);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes an Avro byte sequence.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="bytes">Payload.</param>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a nonnegative Avro integer.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Nonnegative value.</param>
    private static void WriteLong(Stream output, int value)
    {
        var encoded = (uint)value << 1;
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= PayloadBits;
        }

        output.WriteByte((byte)encoded);
    }
}
