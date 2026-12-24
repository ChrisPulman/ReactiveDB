// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Inspects run-end encoding directly in emitted IPC metadata and body buffers.</summary>
public sealed class ArrowRunWireTests
{
    /// <summary>The record batch message discriminator.</summary>
    private const byte RecordBatchTag = 3;

    /// <summary>The message body length field.</summary>
    private const int MessageBodyLength = 3;

    /// <summary>The number of bits in one byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The small run-end width.</summary>
    private const int ShortBitWidth = 16;

    /// <summary>The default run-end width.</summary>
    private const int IntBitWidth = 32;

    /// <summary>The bitmap marking the three nonnull physical values.</summary>
    private const byte ValueValidity = 13;

    /// <summary>The repeated nonnull value.</summary>
    private const int RepeatedValue = 7;

    /// <summary>The final nonnull value.</summary>
    private const int FinalValue = 9;

    /// <summary>The exported column name.</summary>
    private const string Column = "encoded";

    /// <summary>The run-end encoded Arrow union tag.</summary>
    private const byte RunEndEncodedTag = 22;

    /// <summary>The integer Arrow union tag.</summary>
    private const byte IntegerTag = 2;

    /// <summary>The message header field.</summary>
    private const int MessageHeader = 2;

    /// <summary>The schema fields vector.</summary>
    private const int SchemaFields = 1;

    /// <summary>The field type union discriminator.</summary>
    private const int FieldTypeTag = 2;

    /// <summary>The field type table.</summary>
    private const int FieldType = 3;

    /// <summary>The field children vector.</summary>
    private const int FieldChildren = 5;

    /// <summary>The signedness field in an integer type.</summary>
    private const int IntegerSigned = 1;

    /// <summary>The record batch nodes vector.</summary>
    private const int BatchNodes = 1;

    /// <summary>The record batch buffers vector.</summary>
    private const int BatchBuffers = 2;

    /// <summary>The byte width of a node or buffer descriptor.</summary>
    private const int DescriptorBytes = sizeof(long) * 2;

    /// <summary>The expected physical run count.</summary>
    private const int RunCount = 4;

    /// <summary>The number of physical children.</summary>
    private const int ChildCount = 2;

    /// <summary>The number of nodes including the parent.</summary>
    private const int NodeCount = 3;

    /// <summary>The two leaf validity and data buffers; the parent has none.</summary>
    private const int BufferCount = 4;

    /// <summary>The IPC continuation marker.</summary>
    private const int Continuation = -1;

    /// <summary>Checks signed run ends, compressed null runs, and the absence of parent buffers.</summary>
    /// <param name="bitWidth">The physical signed run-end width.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task EmitsRunEndEncodedPhysicalLayout(int bitWidth)
    {
        object?[] values = [7, 7, null, null, 7, 7, 9];
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Column] = values[index] };
        }

        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType> { [Column] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(int)), bitWidth) };
        await using var stream = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None)).IsEqualTo((long)values.Length);
        stream.Position = 0;
        await AssertSchemaAsync(stream, bitWidth);

        var batchMessage = ReadMessage(stream);
        await Assert.That(batchMessage.ReadByte(1)).IsEqualTo(RecordBatchTag);
        var batch = batchMessage.ReadTable(MessageHeader)!.Value;
        var nodes = batch.ReadVector(BatchNodes, DescriptorBytes);
        await Assert.That(nodes.Count).IsEqualTo(NodeCount);
        await Assert.That(batch.ReadInlineInt64(nodes.Start)).IsEqualTo((long)values.Length);
        await Assert.That(batch.ReadInlineInt64(nodes.Start + sizeof(long))).IsEqualTo(0L);
        await Assert.That(batch.ReadInlineInt64(nodes.Start + DescriptorBytes)).IsEqualTo((long)RunCount);
        await Assert.That(batch.ReadInlineInt64(nodes.Start + (DescriptorBytes * ChildCount))).IsEqualTo((long)RunCount);
        await Assert.That(batch.ReadInlineInt64(nodes.Start + (DescriptorBytes * ChildCount) + sizeof(long))).IsEqualTo(1L);
        var buffers = batch.ReadVector(BatchBuffers, DescriptorBytes);
        await Assert.That(buffers.Count).IsEqualTo(BufferCount);
        var body = new byte[checked((int)batchMessage.ReadInt64(MessageBodyLength))];
        stream.ReadExactly(body);
        var endBuffer = buffers.Start + DescriptorBytes;
        var endOffset = checked((int)batch.ReadInlineInt64(endBuffer));
        var byteWidth = bitWidth / BitsPerByte;
        await Assert.That(batch.ReadInlineInt64(endBuffer + sizeof(long))).IsEqualTo((long)(RunCount * byteWidth));
        long[] expectedEnds = [2, 4, 6, 7];
        for (var index = 0; index < RunCount; index++)
        {
            var offset = endOffset + (index * byteWidth);
            var actual = bitWidth switch
            {
                ShortBitWidth => BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(offset)),
                IntBitWidth => BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(offset)),
                _ => BinaryPrimitives.ReadInt64LittleEndian(body.AsSpan(offset)),
            };
            await Assert.That(actual).IsEqualTo(expectedEnds[index]);
        }

        var validityOffset = checked((int)batch.ReadInlineInt64(buffers.Start + (DescriptorBytes * ChildCount)));
        await Assert.That(body[validityOffset]).IsEqualTo(ValueValidity);
        var valueOffset = checked((int)batch.ReadInlineInt64(buffers.Start + (DescriptorBytes * NodeCount)));
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(valueOffset))).IsEqualTo(RepeatedValue);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(valueOffset + (sizeof(int) * ChildCount)))).IsEqualTo(RepeatedValue);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(valueOffset + (sizeof(int) * NodeCount)))).IsEqualTo(FinalValue);
    }

    /// <summary>Checks the emitted schema without invoking the production reader.</summary>
    /// <param name="stream">The emitted IPC stream.</param>
    /// <param name="bitWidth">The expected run-end width.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertSchemaAsync(Stream stream, int bitWidth)
    {
        var schemaMessage = ReadMessage(stream);
        await Assert.That(schemaMessage.ReadByte(1)).IsEqualTo((byte)1);
        var schemaTable = schemaMessage.ReadTable(MessageHeader)!.Value;
        var fields = schemaTable.ReadVector(SchemaFields, sizeof(int));
        await Assert.That(fields.Count).IsEqualTo(1);
        var field = schemaTable.ReadVectorTable(fields.Start, 0);
        await Assert.That(field.ReadByte(FieldTypeTag)).IsEqualTo(RunEndEncodedTag);
        var children = field.ReadVector(FieldChildren, sizeof(int));
        await Assert.That(children.Count).IsEqualTo(ChildCount);
        var runEnds = field.ReadVectorTable(children.Start, 0);
        await Assert.That(runEnds.ReadString(0)).IsEqualTo("run_ends");
        await Assert.That(runEnds.ReadBool(1)).IsFalse();
        await Assert.That(runEnds.ReadByte(FieldTypeTag)).IsEqualTo(IntegerTag);
        var integer = runEnds.ReadTable(FieldType)!.Value;
        await Assert.That(integer.ReadInt32(0)).IsEqualTo(bitWidth);
        await Assert.That(integer.ReadBool(IntegerSigned)).IsTrue();
        await Assert.That(field.ReadVectorTable(children.Start, 1).ReadString(0)).IsEqualTo("values");
    }

    /// <summary>Reads IPC framing without using the production IPC reader.</summary>
    /// <param name="stream">The emitted stream positioned at the next message.</param>
    /// <returns>The metadata root, leaving the stream at the body start.</returns>
    private static ArrowFlatTable ReadMessage(Stream stream)
    {
        Span<byte> word = stackalloc byte[sizeof(int)];
        stream.ReadExactly(word);
        var length = BinaryPrimitives.ReadInt32LittleEndian(word);
        if (length == Continuation)
        {
            stream.ReadExactly(word);
            length = BinaryPrimitives.ReadInt32LittleEndian(word);
        }

        var metadata = new byte[length];
        stream.ReadExactly(metadata);
        return ArrowFlatTable.Root(metadata);
    }
}
