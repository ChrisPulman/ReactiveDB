// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises Avro limits and boolean decoding with small encoded inputs.</summary>
public sealed class AvroLimitCoverageTests
{
    /// <summary>Maximum collection entries permitted in a container.</summary>
    private const int MaximumEntries = 1_000_000;

    /// <summary>Length of the object container synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Varint continuation bit.</summary>
    private const ulong Continuation = 128;

    /// <summary>Varint payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Varint payload bits per byte.</summary>
    private const int PayloadBits = 7;

    /// <summary>Gets the record schema with an array of null values.</summary>
    private static ReadOnlySpan<byte> ArraySchema => """{"type":"record","name":"r","fields":[{"name":"v","type":{"type":"array","items":"null"}}]}"""u8;

    /// <summary>Gets the record schema containing a byte sequence.</summary>
    private static ReadOnlySpan<byte> BytesSchema => """{"type":"record","name":"r","fields":[{"name":"v","type":"bytes"}]}"""u8;

    /// <summary>Gets the record schema containing a boolean.</summary>
    private static ReadOnlySpan<byte> BoolSchema => """{"type":"record","name":"r","fields":[{"name":"v","type":"boolean"}]}"""u8;

    /// <summary>Rejects invalid byte sequence lengths before allocating a buffer.</summary>
    /// <param name="length">Invalid encoded length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(67_108_865L)]
    public async Task RejectsInvalidByteLengths(long length)
    {
        await using var payload = new MemoryStream();
        WriteLong(payload, length);
        await using var stream = Container(BytesSchema, payload.ToArray());
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects accumulated array entries beyond the limit before reading the next block.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsAccumulatedArrayLimit()
    {
        await using var payload = new MemoryStream();
        WriteLong(payload, 1);
        WriteLong(payload, MaximumEntries);
        await using var stream = Container(ArraySchema, payload.ToArray());
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects either sign of a collection block count beyond the limit.</summary>
    /// <param name="count">Invalid array block count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1_000_001L)]
    [Arguments(1_000_001L)]
    public async Task RejectsOversizedArrayBlock(long count)
    {
        await using var payload = new MemoryStream();
        WriteLong(payload, count);
        await using var stream = Container(ArraySchema, payload.ToArray());
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects accumulated metadata entries beyond the limit before reading the next block.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsAccumulatedMetadataLimit()
    {
        await using var stream = new MemoryStream();
        stream.Write("Obj\u0001"u8);
        WriteLong(stream, 1);
        WriteBytes(stream, "x"u8);
        WriteBytes(stream, "y"u8);
        WriteLong(stream, MaximumEntries);
        stream.Position = 0;
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Reads the false boolean wire value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFalseBoolean()
    {
        await using var payload = new MemoryStream();
        payload.WriteByte(0);
        await using var stream = Container(BoolSchema, payload.ToArray());
        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        await Assert.That((bool)row["v"]!).IsFalse();
    }

    /// <summary>Builds an uncompressed container with one record.</summary>
    /// <param name="schema">Record schema JSON bytes.</param>
    /// <param name="payload">Encoded record payload.</param>
    /// <returns>Container stream at the beginning.</returns>
    private static MemoryStream Container(ReadOnlySpan<byte> schema, ReadOnlySpan<byte> payload)
    {
        var stream = new MemoryStream();
        stream.Write("Obj\u0001"u8);
        WriteLong(stream, 1);
        WriteBytes(stream, "avro.schema"u8);
        WriteBytes(stream, schema);
        WriteLong(stream, 0);
        var sync = new byte[SyncLength];
        stream.Write(sync);
        WriteLong(stream, 1);
        WriteBytes(stream, payload);
        stream.Write(sync);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes a length-prefixed byte sequence.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="bytes">Payload bytes.</param>
    private static void WriteBytes(Stream stream, ReadOnlySpan<byte> bytes)
    {
        WriteLong(stream, bytes.Length);
        stream.Write(bytes);
    }

    /// <summary>Writes a zigzag encoded signed integer.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Signed value.</param>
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
