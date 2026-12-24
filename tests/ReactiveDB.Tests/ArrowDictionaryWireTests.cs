// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks dictionary export metadata and bodies independently of the IPC reader.</summary>
public sealed class ArrowDictionaryWireTests
{
    /// <summary>Rows in a full export batch.</summary>
    private const int BatchRows = 4096;

    /// <summary>Maximum distinct values configured for signed byte indices.</summary>
    private const int Cardinality = 128;

    /// <summary>Continuation marker and metadata length prefix size.</summary>
    private const int PrefixSize = 8;

    /// <summary>Width of a buffer offset and length pair.</summary>
    private const int BufferSize = 16;

    /// <summary>Message discriminator field.</summary>
    private const int HeaderTypeField = 1;

    /// <summary>Message header field.</summary>
    private const int HeaderField = 2;

    /// <summary>Message body length field.</summary>
    private const int BodyLengthField = 3;

    /// <summary>Schema fields vector field.</summary>
    private const int FieldsField = 1;

    /// <summary>Field dictionary encoding field.</summary>
    private const int EncodingField = 4;

    /// <summary>Dictionary identifier field.</summary>
    private const int IdField = 0;

    /// <summary>Dictionary index type field.</summary>
    private const int IndexTypeField = 1;

    /// <summary>Integer bit width field.</summary>
    private const int BitWidthField = 0;

    /// <summary>Integer signedness field.</summary>
    private const int SignedField = 1;

    /// <summary>Dictionary data batch field.</summary>
    private const int DataField = 1;

    /// <summary>Dictionary delta flag field.</summary>
    private const int DeltaField = 2;

    /// <summary>Record batch row count field.</summary>
    private const int LengthField = 0;

    /// <summary>Record batch buffers vector field.</summary>
    private const int BuffersField = 2;

    /// <summary>Schema header discriminator.</summary>
    private const byte SchemaHeader = 1;

    /// <summary>Dictionary header discriminator.</summary>
    private const byte DictionaryHeader = 2;

    /// <summary>Record batch header discriminator.</summary>
    private const byte RecordHeader = 3;

    /// <summary>Signed byte index bit width.</summary>
    private const int IndexBits = 8;

    /// <summary>Dictionary identifier equals the zero-based column ordinal.</summary>
    private const long DictionaryId = 0;

    /// <summary>Number of full batches before the final new value.</summary>
    private const int FullBatches = 2;

    /// <summary>Number of initial dictionary values and alternating index period.</summary>
    private const int InitialValues = 2;

    /// <summary>Buffer ordinal containing UTF-8 data.</summary>
    private const int ValuesBuffer = 2;

    /// <summary>First record message ordinal.</summary>
    private const int FirstRecord = 2;

    /// <summary>Final dictionary index after the appended delta.</summary>
    private const byte BlueIndex = 2;

    /// <summary>Exported column name.</summary>
    private const string Column = "value";

    /// <summary>Expected message header order.</summary>
    private static readonly byte[] ExpectedHeaders = [SchemaHeader, DictionaryHeader, RecordHeader, RecordHeader, DictionaryHeader, RecordHeader];

    /// <summary>Writes only new dictionary values before each dependent batch and preserves first-seen indices.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WritesBaseDictionaryAndOnlyNecessaryDelta()
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        for (var row = 0; row < BatchRows * FullBatches; row++)
        {
            rows.Add(new Dictionary<string, object?> { [Column] = row < BatchRows && row % InitialValues != 0 ? "green" : "red" });
        }

        rows.Add(new Dictionary<string, object?> { [Column] = "blue" });
        var schema = new Dictionary<string, Type> { [Column] = typeof(string) };
        await using var destination = new MemoryStream();
        var count = await ArrowIpc.WriteDictionaryStreamAsync(rows.ToAsyncEnumerable(), schema, new([Column], Cardinality), destination, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)rows.Count);
        var frames = ReadFrames(destination.ToArray());
        await Assert.That(frames.Count).IsEqualTo(ExpectedHeaders.Length);
        for (var index = 0; index < ExpectedHeaders.Length; index++)
        {
            await Assert.That(frames[index].Message.ReadByte(HeaderTypeField)).IsEqualTo(ExpectedHeaders[index]);
        }

        var schemaTable = frames[0].Message.ReadTable(HeaderField)!.Value;
        var (fields, fieldCount) = schemaTable.ReadVector(FieldsField, sizeof(int));
        await Assert.That(fieldCount).IsEqualTo(1);
        var encoding = schemaTable.ReadVectorTable(fields, 0).ReadTable(EncodingField)!.Value;
        await Assert.That(encoding.ReadInt64(IdField)).IsEqualTo(DictionaryId);
        var indexType = encoding.ReadTable(IndexTypeField)!.Value;
        await Assert.That(indexType.ReadInt32(BitWidthField)).IsEqualTo(IndexBits);
        await Assert.That(indexType.ReadBool(SignedField)).IsTrue();
        await AssertDictionaryAsync(frames[1], false, ["red", "green"]);
        await AssertDictionaryAsync(frames[4], true, ["blue"]);
        var alternating = new byte[BatchRows];
        for (var row = 0; row < alternating.Length; row++)
        {
            alternating[row] = (byte)(row % InitialValues);
        }

        await AssertIndicesAsync(frames[FirstRecord], alternating);
        await AssertIndicesAsync(frames[3], new byte[BatchRows]);
        await AssertIndicesAsync(frames[5], [BlueIndex]);
    }

    /// <summary>Reads framed messages without decoding Arrow values.</summary>
    /// <param name="bytes">Complete encoded stream.</param>
    /// <returns>Metadata and body for each message before the end marker.</returns>
    private static List<(ArrowFlatTable Message, byte[] Body)> ReadFrames(byte[] bytes)
    {
        var frames = new List<(ArrowFlatTable Message, byte[] Body)>();
        var position = 0;
        while (position < bytes.Length)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position + sizeof(int)));
            if (length == 0)
            {
                break;
            }

            var message = ArrowFlatTable.Root(bytes.AsSpan(position + PrefixSize, length).ToArray());
            var bodyLength = checked((int)message.ReadInt64(BodyLengthField));
            position += PrefixSize + length;
            frames.Add((message, bytes.AsSpan(position, bodyLength).ToArray()));
            position += bodyLength;
        }

        return frames;
    }

    /// <summary>Checks dictionary identity, delta status, row count and ordered UTF-8 payload.</summary>
    /// <param name="frame">Dictionary message and body.</param>
    /// <param name="delta">Expected delta flag.</param>
    /// <param name="expected">Expected values in insertion order.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertDictionaryAsync((ArrowFlatTable Message, byte[] Body) frame, bool delta, string[] expected)
    {
        var dictionary = frame.Message.ReadTable(HeaderField)!.Value;
        await Assert.That(dictionary.ReadInt64(IdField)).IsEqualTo(DictionaryId);
        await Assert.That(dictionary.ReadBool(DeltaField)).IsEqualTo(delta);
        var batch = dictionary.ReadTable(DataField)!.Value;
        await Assert.That(batch.ReadInt64(LengthField)).IsEqualTo((long)expected.Length);
        var offsets = ReadBuffer(batch, frame.Body, 1);
        var values = ReadBuffer(batch, frame.Body, ValuesBuffer);
        var actual = new string[expected.Length];
        for (var index = 0; index < actual.Length; index++)
        {
            var start = BinaryPrimitives.ReadInt32LittleEndian(offsets.AsSpan(index * sizeof(int)));
            var end = BinaryPrimitives.ReadInt32LittleEndian(offsets.AsSpan((index + 1) * sizeof(int)));
            actual[index] = Encoding.UTF8.GetString(values.AsSpan(start, end - start));
        }

        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks exact row counts and physical signed-byte index payloads.</summary>
    /// <param name="frame">Record message and body.</param>
    /// <param name="expected">Expected first-seen dictionary indices.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertIndicesAsync((ArrowFlatTable Message, byte[] Body) frame, byte[] expected)
    {
        var batch = frame.Message.ReadTable(HeaderField)!.Value;
        await Assert.That(batch.ReadInt64(LengthField)).IsEqualTo((long)expected.Length);
        await Assert.That(ReadBuffer(batch, frame.Body, 1).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Extracts one body buffer using its wire offset and length.</summary>
    /// <param name="batch">Record batch metadata.</param>
    /// <param name="body">Message body.</param>
    /// <param name="index">Buffer ordinal.</param>
    /// <returns>The exact buffer payload without alignment padding.</returns>
    private static byte[] ReadBuffer(ArrowFlatTable batch, byte[] body, int index)
    {
        var (buffers, _) = batch.ReadVector(BuffersField, BufferSize);
        var entry = buffers + (index * BufferSize);
        var offset = checked((int)batch.ReadInlineInt64(entry));
        var length = checked((int)batch.ReadInlineInt64(entry + sizeof(long)));
        return body.AsSpan(offset, length).ToArray();
    }
}
