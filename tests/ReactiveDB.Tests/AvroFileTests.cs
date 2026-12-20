// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Encoded Avro container interoperability and corruption checks.</summary>
public sealed class AvroFileTests
{
    /// <summary>Number of records and array elements in the fixture.</summary>
    private const int PairCount = 2;

    /// <summary>First record identifier.</summary>
    private const long FirstId = 7;

    /// <summary>Second record identifier.</summary>
    private const long SecondId = 8;

    /// <summary>Negative fixture array element.</summary>
    private const int NegativeElement = -2;

    /// <summary>Avro base-128 continuation bit.</summary>
    private const ulong ContinuationBit = 128;

    /// <summary>Mask of payload bits in an encoded byte.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Bits of payload per encoded byte.</summary>
    private const int PayloadBits = 7;

    /// <summary>Final deflate block with a reserved block type.</summary>
    private const byte ReservedDeflateHeader = 0x07;

    /// <summary>Final deflate block with a reserved block type.</summary>
    private static readonly byte[] InvalidDeflate = [ReservedDeflateHeader];

    /// <summary>Gets the metadata key used to select the codec.</summary>
    private static ReadOnlySpan<byte> CodecKey => "avro.codec"u8;

    /// <summary>Reads nullable strings and arrays under both supported codecs.</summary>
    /// <param name="deflate">Whether the block uses raw deflate compression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsRecords(bool deflate)
    {
        await using var stream = Container(deflate);
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = await AvroFile.ReadAsync(stream, operation.Token).ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(FirstId);
        await Assert.That(rows[0]["name"]).IsEqualTo("hello");
        var items = (object?[])rows[0]["items"]!;
        await Assert.That(items.Length).IsEqualTo(PairCount);
        await Assert.That(items[0]).IsEqualTo(1);
        await Assert.That(items[1]).IsEqualTo(NegativeElement);
        await Assert.That(rows[1]["id"]).IsEqualTo(SecondId);
        await Assert.That(rows[1]["name"]).IsNull();
        await Assert.That(((object?[])rows[1]["items"]!).Length).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects a corrupted synchronization marker.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsSyncMismatch()
    {
        await using var encoded = Container(false);
        var bytes = encoded.ToArray();
        bytes[^1] ^= 1;
        await using var source = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(source).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid magic and unsupported codecs before yielding records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidHeader()
    {
        await using var encoded = Container(false);
        var bytes = encoded.ToArray();
        bytes[0] = 0;
        await using var badMagic = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(badMagic).ToArrayAsync()).Throws<InvalidDataException>();
        bytes = encoded.ToArray();
        var codec = bytes.AsSpan().IndexOf(CodecKey) + CodecKey.Length + 1;
        "brot"u8.CopyTo(bytes.AsSpan(codec));
        await using var badCodec = new MemoryStream(bytes);
        await Assert.That(async () => await AvroFile.ReadAsync(badCodec).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a truncated block and observes pre-cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncationAndCancellation()
    {
        await using var encoded = Container(false);
        await using var truncated = new MemoryStream(encoded.ToArray()[..^1]);
        await Assert.That(async () => await AvroFile.ReadAsync(truncated).ToArrayAsync()).Throws<EndOfStreamException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AvroFile.ReadAsync(encoded, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects zero and negative record counts following a complete block.</summary>
    /// <param name="countByte">Zigzag-encoded invalid count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)1)]
    public async Task RejectsInvalidBlockCount(byte countByte)
    {
        await using var encoded = Container(false);
        encoded.Position = encoded.Length;
        encoded.WriteByte(countByte);
        encoded.Position = 0;
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a block count whose variable-length integer is truncated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncatedBlockCount()
    {
        await using var encoded = Container(false);
        encoded.Position = encoded.Length;
        encoded.WriteByte((byte)ContinuationBit);
        encoded.Position = 0;
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<EndOfStreamException>();
    }

    /// <summary>Rejects a record count beyond the supported block limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedBlockCount()
    {
        const int oversizedCount = 1_000_001;
        await using var encoded = Container(false);
        encoded.Position = encoded.Length;
        WriteLong(encoded, oversizedCount);
        encoded.Position = 0;
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a variable-length block count that exceeds 64 bits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOverflowingBlockCount()
    {
        const int precedingBytes = 9;
        await using var encoded = Container(false);
        encoded.Position = encoded.Length;
        for (var index = 0; index < precedingBytes; index++)
        {
            encoded.WriteByte((byte)ContinuationBit);
        }

        encoded.WriteByte(PairCount);
        encoded.Position = 0;
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects bytes left over after decoding the declared records.</summary>
    /// <param name="deflate">Whether the block is compressed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsTrailingRecordBytes(bool deflate)
    {
        await using var encoded = Container(deflate, trailingByte: true);
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compressed block that expands beyond the decoded-size limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedDecodedBlock()
    {
        await using var encoded = Container(true, oversizedBlock: true);
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compressed block containing an invalid deflate block type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidDeflateBlock()
    {
        await using var encoded = Container(true, malformedDeflate: true);
        await Assert.That(async () => await AvroFile.ReadAsync(encoded).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Creates independent wire bytes for two records.</summary>
    /// <param name="deflate">Whether to compress the block with deflate.</param>
    /// <param name="trailingByte">Whether to append an extra byte to the record block.</param>
    /// <param name="oversizedBlock">Whether the compressed block expands past the limit.</param>
    /// <param name="malformedDeflate">Whether to replace compressed data with an invalid block.</param>
    /// <returns>A stream positioned at the start of the container.</returns>
    private static MemoryStream Container(bool deflate, bool trailingByte = false, bool oversizedBlock = false, bool malformedDeflate = false)
    {
        var schema = """
            {"type":"record","name":"sample","fields":[
              {"name":"id","type":"long"},{"name":"name","type":["null","string"]},
              {"name":"items","type":{"type":"array","items":"int"}}]}
            """u8;
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, PairCount);
        WriteBytes(output, "avro.schema"u8);
        WriteBytes(output, schema);
        WriteBytes(output, CodecKey);
        WriteBytes(output, deflate ? "deflate"u8 : "null"u8);
        WriteLong(output, 0);
        var sync = new byte[16];
        output.Write(sync);
        using var records = new MemoryStream();
        WriteLong(records, FirstId);
        WriteLong(records, 1);
        WriteBytes(records, "hello"u8);
        WriteLong(records, NegativeElement);
        WriteLong(records, PairCount);
        WriteLong(records, 1);
        WriteLong(records, NegativeElement);
        WriteLong(records, 0);
        WriteLong(records, SecondId);
        WriteLong(records, 0);
        WriteLong(records, 0);
        if (trailingByte)
        {
            records.WriteByte(0);
        }

        var payload = records.ToArray();
        if (deflate)
        {
            payload = malformedDeflate ? InvalidDeflate : Compress(payload, oversizedBlock);
        }

        WriteLong(output, PairCount);
        WriteBytes(output, payload);
        output.Write(sync);
        output.Position = 0;
        return output;
    }

    /// <summary>Compresses the record payload or an oversized sequence of zero bytes.</summary>
    /// <param name="payload">Ordinary uncompressed record bytes.</param>
    /// <param name="oversized">Whether to generate a block beyond the decoded limit.</param>
    /// <returns>Raw deflate bytes.</returns>
    private static byte[] Compress(byte[] payload, bool oversized)
    {
        using var compressed = new MemoryStream();
        using (var encoder = new DeflateStream(compressed, CompressionLevel.Fastest, true))
        {
            if (oversized)
            {
                const int chunkBytes = 8192;
                const int chunks = (64 * 1024 * 1024 / chunkBytes) + 1;
                var chunk = new byte[chunkBytes];
                for (var index = 0; index < chunks; index++)
                {
                    encoder.Write(chunk);
                }
            }
            else
            {
                encoder.Write(payload);
            }
        }

        return compressed.ToArray();
    }

    /// <summary>Writes a length-prefixed value.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="bytes">Bytes to write.</param>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a zigzag integer.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Signed value to encode.</param>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= ContinuationBit)
        {
            output.WriteByte((byte)((encoded & PayloadMask) | ContinuationBit));
            encoded >>= PayloadBits;
        }

        output.WriteByte((byte)encoded);
    }
}
