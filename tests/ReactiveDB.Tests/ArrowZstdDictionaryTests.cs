// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises compressed dictionary values and compressed dictionary indices together.</summary>
public sealed class ArrowZstdDictionaryTests
{
    /// <summary>Dictionary identifier used by the schema and dictionary message.</summary>
    private const long DictionaryId = 7;

    /// <summary>Dictionary message header union value.</summary>
    private const byte DictionaryType = 2;

    /// <summary>Dictionary encoding field in the schema.</summary>
    private const int DictionarySlot = 4;

    /// <summary>Record batch compression metadata field.</summary>
    private const int CompressionSlot = 3;

    /// <summary>Zstandard compression codec union value.</summary>
    private const byte ZstdCodec = 1;

    /// <summary>LZ4 frame magic number in little-endian byte order.</summary>
    private const uint Lz4FrameMagic = 0x184D2204;

    /// <summary>LZ4 frame version and independent-block flags.</summary>
    private const byte Lz4FrameFlags = 0x60;

    /// <summary>LZ4 frame block descriptor for a 64 KiB maximum block.</summary>
    private const byte Lz4BlockDescriptor = 0x40;

    /// <summary>LZ4 header checksum for the selected flags and descriptor.</summary>
    private const byte Lz4HeaderChecksum = 0x82;

    /// <summary>Number of bits occupied by the match-length nibble in an LZ4 token.</summary>
    private const int Lz4LiteralShift = 4;

    /// <summary>Size of the fixed LZ4 frame header.</summary>
    private const int Lz4HeaderLength = 7;

    /// <summary>Size of the LZ4 block-length field and end marker.</summary>
    private const int Lz4LengthFieldSize = sizeof(int);

    /// <summary>Arrow body buffer alignment and uncompressed length prefix width.</summary>
    private const int Alignment = sizeof(long);

    /// <summary>Integer schema bit width.</summary>
    private const int IntegerBits = 32;

    /// <summary>First dictionary value.</summary>
    private const int FirstValue = 11;

    /// <summary>Second dictionary value.</summary>
    private const int SecondValue = 22;

    /// <summary>Final row index in the reordered index batch.</summary>
    private const int LastRow = 2;

    /// <summary>Arrow sentinel for a buffer stored without compression.</summary>
    private const long Uncompressed = -1;

    /// <summary>Reads independently compressed values and indices, including raw fallback buffers.</summary>
    /// <param name="rawValues">Whether dictionary values use the uncompressed sentinel.</param>
    /// <param name="rawIndices">Whether dictionary indices use the uncompressed sentinel.</param>
    /// <param name="lz4">Whether to use LZ4 instead of Zstandard.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    public async Task ReadsCompressedDictionaryAndIndices(bool rawValues, bool rawIndices, bool lz4)
    {
        var field = ArrowFlatBuilder.IntField("v", IntegerBits, true);
        field[DictionarySlot] = new SortedDictionary<int, object> { [0] = DictionaryId };
        var dictionary = CompressedBatch([FirstValue, SecondValue], rawValues, lz4);
        var header = new SortedDictionary<int, object> { [0] = DictionaryId, [1] = dictionary.Batch };
        await using var stream = new MemoryStream([
            .. ArrowFlatBuilder.SchemaFrame(field),
            .. ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, dictionary.Body.Length), dictionary.Body),
            .. IndexFrame(rawIndices, lz4),
        ]);
        var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo(SecondValue);
        await Assert.That(batch.GetValue(1, 0)).IsEqualTo(FirstValue);
        await Assert.That(batch.GetValue(LastRow, 0)).IsEqualTo(SecondValue);
    }

    /// <summary>Creates a compressed index batch that reorders and repeats dictionary entries.</summary>
    /// <param name="raw">Whether to store the buffer using the raw fallback.</param>
    /// <param name="lz4">Whether to use LZ4 instead of Zstandard.</param>
    /// <returns>The framed record batch.</returns>
    private static byte[] IndexFrame(bool raw, bool lz4)
    {
        var indices = CompressedBatch([1, 0, 1], raw, lz4);
        return ArrowFlatBuilder.BatchFrame(indices.Batch, indices.Body);
    }

    /// <summary>Creates an integer batch with Arrow per-buffer compression metadata.</summary>
    /// <param name="values">Integer buffer values.</param>
    /// <param name="raw">Whether to use the raw fallback length prefix.</param>
    /// <param name="lz4">Whether to use LZ4 instead of Zstandard.</param>
    /// <returns>The batch metadata and aligned body.</returns>
    private static (SortedDictionary<int, object> Batch, byte[] Body) CompressedBatch(int[] values, bool raw, bool lz4)
    {
        var plain = new byte[values.Length * sizeof(int)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(index * sizeof(int)), values[index]);
        }

        using var compressor = new ZstdSharp.Compressor();
        var payload = plain;
        if (!raw)
        {
            payload = lz4 ? Lz4Frame(plain) : compressor.Wrap(plain).ToArray();
        }

        var bufferLength = Alignment + payload.Length;
        var body = new byte[(bufferLength + Alignment - 1) / Alignment * Alignment];
        BinaryPrimitives.WriteInt64LittleEndian(body, raw ? Uncompressed : plain.Length);
        payload.CopyTo(body, Alignment);
        var batch = ArrowFlatBuilder.Batch(values.Length, [values.Length, 0], [0, 0, 0, bufferLength]);
        batch[CompressionSlot] = lz4 ? new SortedDictionary<int, object>() : new SortedDictionary<int, object> { [0] = ZstdCodec };
        return (batch, body);
    }

    /// <summary>Creates an LZ4 frame containing a single literal-only compressed block.</summary>
    /// <param name="plain">The short payload to encode.</param>
    /// <returns>The complete LZ4 frame.</returns>
    private static byte[] Lz4Frame(byte[] plain)
    {
        var frame = new byte[Lz4HeaderLength + Lz4LengthFieldSize + 1 + plain.Length + Lz4LengthFieldSize];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, Lz4FrameMagic);
        frame[sizeof(uint)] = Lz4FrameFlags;
        frame[sizeof(uint) + 1] = Lz4BlockDescriptor;
        frame[Lz4HeaderLength - 1] = Lz4HeaderChecksum;
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(Lz4HeaderLength), 1 + plain.Length);
        frame[Lz4HeaderLength + Lz4LengthFieldSize] = (byte)(plain.Length << Lz4LiteralShift);
        plain.CopyTo(frame, Lz4HeaderLength + Lz4LengthFieldSize + 1);
        return frame;
    }
}
