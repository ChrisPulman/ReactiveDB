// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Inspects compressed IPC wire metadata without using the IPC reader.</summary>
public sealed class ArrowZstdMetadataTests
{
    /// <summary>Continuation marker and metadata length prefix width.</summary>
    private const int PrefixSize = 8;

    /// <summary>Arrow IPC buffer alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Message header discriminator field.</summary>
    private const int HeaderTypeField = 1;

    /// <summary>Message header table field.</summary>
    private const int HeaderField = 2;

    /// <summary>Message body byte length field.</summary>
    private const int BodyLengthField = 3;

    /// <summary>Schema feature vector field.</summary>
    private const int FeaturesField = 3;

    /// <summary>Compressed body feature identifier.</summary>
    private const long CompressedBodyFeature = 2;

    /// <summary>Record batch buffers vector field.</summary>
    private const int BuffersField = 2;

    /// <summary>Record batch compression table field.</summary>
    private const int CompressionField = 3;

    /// <summary>Compression codec field.</summary>
    private const int CodecField = 0;

    /// <summary>Compression method field.</summary>
    private const int MethodField = 1;

    /// <summary>LZ4 frame codec identifier.</summary>
    private const byte Lz4Codec = 0;

    /// <summary>Zstandard codec identifier.</summary>
    private const byte ZstdCodec = 1;

    /// <summary>Per-buffer compression method identifier.</summary>
    private const byte BufferMethod = 0;

    /// <summary>Schema message discriminator.</summary>
    private const byte SchemaMessage = 1;

    /// <summary>Record batch message discriminator.</summary>
    private const byte BatchMessage = 3;

    /// <summary>Width of an Arrow buffer offset and length pair.</summary>
    private const int BufferSize = 16;

    /// <summary>Marker for an uncompressed buffer inside a compressed batch.</summary>
    private const long RawBuffer = -1;

    /// <summary>Little-endian LZ4 frame magic.</summary>
    private const uint Lz4Magic = 0x184D2204;

    /// <summary>Little-endian Zstandard frame magic.</summary>
    private const uint ZstdMagic = 0xFD2FB528;

    /// <summary>Repeated UTF-8 payload length that benefits from compression.</summary>
    private const int PayloadLength = 8192;

    /// <summary>Name of the tiny Boolean column.</summary>
    private const string FlagName = "flag";

    /// <summary>Name of the compressible string column.</summary>
    private const string TextName = "text";

    /// <summary>Checks feature negotiation, codec, alignment, raw fallback and actual frame bytes.</summary>
    /// <param name="codec">Expected compression codec.</param>
    /// <param name="frameMagic">Expected frame magic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Lz4Codec, Lz4Magic)]
    [Arguments(ZstdCodec, ZstdMagic)]
    public async Task WritesInteroperableCompressionMetadataAndBufferFrames(byte codec, uint frameMagic)
    {
        var schema = new Dictionary<string, Type> { [FlagName] = typeof(bool), [TextName] = typeof(string) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [FlagName] = true, [TextName] = new string('x', PayloadLength) },
        ];
        await using var output = new MemoryStream();
        var written = codec == Lz4Codec
            ? await ArrowIpc.WriteLz4StreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)
            : await ArrowIpc.WriteZstdStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)rows.Length);
        var bytes = output.ToArray();
        var batchStart = await AssertSchemaAsync(bytes);
        await Assert.That(batchStart % Alignment).IsEqualTo(0);
        var batchLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(batchStart + sizeof(int)));
        var message = ArrowFlatTable.Root(bytes.AsSpan(batchStart + PrefixSize, batchLength).ToArray());
        await Assert.That(message.ReadByte(HeaderTypeField)).IsEqualTo(BatchMessage);
        var bodyStart = batchStart + PrefixSize + batchLength;
        await Assert.That(bodyStart % Alignment).IsEqualTo(0);
        await Assert.That(message.ReadInt64(BodyLengthField) % Alignment).IsEqualTo(0L);
        var batch = message.ReadTable(HeaderField)!.Value;
        var compression = batch.ReadTable(CompressionField)!.Value;
        await Assert.That(compression.ReadByte(CodecField)).IsEqualTo(codec);
        await Assert.That(compression.ReadByte(MethodField)).IsEqualTo(BufferMethod);
        var (buffers, bufferCount) = batch.ReadVector(BuffersField, BufferSize);
        var sawTinyRawBuffer = false;
        var sawCompressedFrame = false;
        for (var index = 0; index < bufferCount; index++)
        {
            var entry = buffers + (index * BufferSize);
            var offset = batch.ReadInlineInt64(entry);
            var length = batch.ReadInlineInt64(entry + sizeof(long));
            await Assert.That(offset % Alignment).IsEqualTo(0L);
            if (length == 0)
            {
                continue;
            }

            var start = checked(bodyStart + (int)offset);
            var originalLength = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(start));
            if (originalLength == RawBuffer)
            {
                sawTinyRawBuffer |= length == sizeof(long) + sizeof(byte);
            }
            else
            {
                await Assert.That(originalLength > 0).IsTrue();
                await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start + sizeof(long)))).IsEqualTo(frameMagic);
                sawCompressedFrame = true;
            }
        }

        await Assert.That(sawTinyRawBuffer).IsTrue();
        await Assert.That(sawCompressedFrame).IsTrue();
    }

    /// <summary>Checks the schema feature and returns the start of the batch.</summary>
    /// <param name="bytes">Encoded stream.</param>
    /// <returns>Batch start offset.</returns>
    private static async Task<int> AssertSchemaAsync(byte[] bytes)
    {
        var schemaLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(sizeof(int)));
        var schemaMessage = ArrowFlatTable.Root(bytes.AsSpan(PrefixSize, schemaLength).ToArray());
        await Assert.That(schemaMessage.ReadByte(HeaderTypeField)).IsEqualTo(SchemaMessage);
        var schemaTable = schemaMessage.ReadTable(HeaderField)!.Value;
        var (features, featureCount) = schemaTable.ReadVector(FeaturesField, sizeof(long));
        await Assert.That(featureCount).IsEqualTo(1);
        await Assert.That(schemaTable.ReadInlineInt64(features)).IsEqualTo(CompressedBodyFeature);
        return PrefixSize + schemaLength;
    }
}
