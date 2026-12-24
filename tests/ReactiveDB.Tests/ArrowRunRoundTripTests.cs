// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Round trips run-end encoded scalar columns through Arrow IPC.</summary>
public sealed class ArrowRunRoundTripTests
{
    /// <summary>Encoded text column name.</summary>
    private const string TextColumn = "text";

    /// <summary>Unencoded scalar column name.</summary>
    private const string ScalarColumn = "scalar";

    /// <summary>Encoded integer column name.</summary>
    private const string NumberColumn = "number";

    /// <summary>Width of the padded file magic and message prefix.</summary>
    private const int PrefixSize = 8;

    /// <summary>Message header table field.</summary>
    private const int HeaderField = 2;

    /// <summary>Schema fields vector field.</summary>
    private const int FieldsField = 1;

    /// <summary>Field type discriminator field.</summary>
    private const int KindField = 2;

    /// <summary>Field type descriptor field.</summary>
    private const int TypeField = 3;

    /// <summary>Field children vector field.</summary>
    private const int ChildrenField = 5;

    /// <summary>Integer descriptor bit width field.</summary>
    private const int WidthField = 0;

    /// <summary>Integer descriptor signedness field.</summary>
    private const int SignedField = 1;

    /// <summary>Arrow run-end encoded type discriminator.</summary>
    private const byte RunEndKind = 22;

    /// <summary>Arrow integer type discriminator.</summary>
    private const byte IntegerKind = 2;

    /// <summary>Index of the encoded text field.</summary>
    private const int TextIndex = 0;

    /// <summary>Index of the encoded number field.</summary>
    private const int NumberIndex = 2;

    /// <summary>Number of top-level fields.</summary>
    private const int FieldCount = 3;

    /// <summary>Number of physical children in a run-end field.</summary>
    private const int ChildCount = 2;

    /// <summary>A nonzero integer used in repeated runs.</summary>
    private const int RepeatedNumber = 17;

    /// <summary>A negative integer used in alternating runs.</summary>
    private const int AlternateNumber = -42;

    /// <summary>Text used for isolated values.</summary>
    private const string SingleValue = "single";

    /// <summary>Round trips repeated, null, singleton and alternating runs in each format.</summary>
    /// <param name="width">The signed run-end integer width.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">The IPC buffer compression mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(16, false, ArrowIpcCompression.None)]
    [Arguments(16, false, ArrowIpcCompression.Lz4)]
    [Arguments(16, false, ArrowIpcCompression.Zstandard)]
    [Arguments(16, true, ArrowIpcCompression.None)]
    [Arguments(16, true, ArrowIpcCompression.Lz4)]
    [Arguments(16, true, ArrowIpcCompression.Zstandard)]
    [Arguments(32, false, ArrowIpcCompression.None)]
    [Arguments(32, false, ArrowIpcCompression.Lz4)]
    [Arguments(32, false, ArrowIpcCompression.Zstandard)]
    [Arguments(32, true, ArrowIpcCompression.None)]
    [Arguments(32, true, ArrowIpcCompression.Lz4)]
    [Arguments(32, true, ArrowIpcCompression.Zstandard)]
    [Arguments(64, false, ArrowIpcCompression.None)]
    [Arguments(64, false, ArrowIpcCompression.Lz4)]
    [Arguments(64, false, ArrowIpcCompression.Zstandard)]
    [Arguments(64, true, ArrowIpcCompression.None)]
    [Arguments(64, true, ArrowIpcCompression.Lz4)]
    [Arguments(64, true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsRunsAsync(int width, bool file, ArrowIpcCompression compression)
    {
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [TextColumn] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(string)), width),
            [ScalarColumn] = ArrowNestedType.Scalar(typeof(int)),
            [NumberColumn] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(int)), width),
        };
        object?[] text = ["repeat", "repeat", null, null, SingleValue, "alternate", SingleValue, "alternate"];
        object?[] numbers = [RepeatedNumber, RepeatedNumber, null, null, AlternateNumber, RepeatedNumber, AlternateNumber, RepeatedNumber];
        var rows = new IReadOnlyDictionary<string, object?>[text.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [TextColumn] = text[index], [ScalarColumn] = index, [NumberColumn] = numbers[index] };
        }

        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)rows.Length);
        await AssertSchemaAsync(stream.ToArray(), file, width);

        stream.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(actual[index][TextColumn]).IsEqualTo(text[index]);
            await Assert.That(actual[index][ScalarColumn]).IsEqualTo(index);
            await Assert.That(actual[index][NumberColumn]).IsEqualTo(numbers[index]);
        }
    }

    /// <summary>Round trips a record batch containing exactly one encoded value.</summary>
    /// <param name="width">The signed run-end integer width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task RoundTripsSingleRowAsync(int width)
    {
        var schema = new Dictionary<string, ArrowNestedType> { [TextColumn] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(string)), width) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [TextColumn] = SingleValue },
        ];
        await using var stream = new MemoryStream();
        var written = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo(1L);
        stream.Position = 0;
        var actual = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0][TextColumn]).IsEqualTo(SingleValue);
    }

    /// <summary>Checks physical type tags and signed run-end widths in the written schema.</summary>
    /// <param name="bytes">The encoded stream or file.</param>
    /// <param name="file">Whether a padded file header precedes the schema.</param>
    /// <param name="width">The expected run-end bit width.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertSchemaAsync(byte[] bytes, bool file, int width)
    {
        var start = file ? PrefixSize : 0;
        var metadataLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + sizeof(int)));
        var message = ArrowFlatTable.Root(bytes.AsSpan(start + PrefixSize, metadataLength).ToArray());
        var schema = message.ReadTable(HeaderField)!.Value;
        var (fields, count) = schema.ReadVector(FieldsField, sizeof(int));
        await Assert.That(count).IsEqualTo(FieldCount);
        await AssertRunFieldAsync(schema.ReadVectorTable(fields, TextIndex), width);
        await AssertRunFieldAsync(schema.ReadVectorTable(fields, NumberIndex), width);
    }

    /// <summary>Checks one physical run-end field and its run-end child descriptor.</summary>
    /// <param name="field">The physical field table.</param>
    /// <param name="width">The expected run-end bit width.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRunFieldAsync(ArrowFlatTable field, int width)
    {
        await Assert.That(field.ReadByte(KindField)).IsEqualTo(RunEndKind);
        var (children, count) = field.ReadVector(ChildrenField, sizeof(int));
        await Assert.That(count).IsEqualTo(ChildCount);
        var runEnds = field.ReadVectorTable(children, 0);
        await Assert.That(runEnds.ReadByte(KindField)).IsEqualTo(IntegerKind);
        var descriptor = runEnds.ReadTable(TypeField)!.Value;
        await Assert.That(descriptor.ReadInt32(WidthField)).IsEqualTo(width);
        await Assert.That(descriptor.ReadBool(SignedField)).IsTrue();
    }
}
