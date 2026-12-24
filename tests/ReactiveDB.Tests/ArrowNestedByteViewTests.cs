// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies byte-view leaves within managed nested Arrow windows.</summary>
public sealed class ArrowNestedByteViewTests
{
    /// <summary>Map with string view keys and struct values.</summary>
    private const string Entries = "entries";

    /// <summary>Map with binary view keys and string view values.</summary>
    private const string Labels = "labels";

    /// <summary>Binary view struct field.</summary>
    private const string Data = "data";

    /// <summary>String view list struct field.</summary>
    private const string Texts = "texts";

    /// <summary>Binary view list struct field.</summary>
    private const string Blobs = "blobs";

    /// <summary>Number of rows in the selected source window.</summary>
    private const int WindowLength = 3;

    /// <summary>Index of the populated row in the selected window.</summary>
    private const int PopulatedRow = 2;

    /// <summary>Number of entries in the populated struct map.</summary>
    private const int EntryCount = 3;

    /// <summary>Number of entries in the populated label map.</summary>
    private const int LabelCount = 2;

    /// <summary>Number of values in each populated list.</summary>
    private const int ListCount = 3;

    /// <summary>String long enough to require out-of-line view storage.</summary>
    private const string LongText = "a long string with 東京";

    /// <summary>Binary value long enough to require out-of-line view storage.</summary>
    private static readonly byte[] LongBytes = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>Inline binary view value.</summary>
    private static readonly byte[] ShortBytes = [42, 0];

    /// <summary>Round trips nested view values and null containers through a sliced managed export.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsNestedViewSlice(bool file)
    {
        var source = await CreateBatchAsync();
        var slice = source.Slice(1, WindowLength);
        await using var destination = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteFileAsync(slice, destination, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(slice, destination, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)WindowLength);
        destination.Position = 0;
        var result = await (file
            ? ArrowIpc.ReadFileBatchesAsync(destination, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(destination, CancellationToken.None)).SingleAsync();

        await Assert.That(result.Length).IsEqualTo(WindowLength);
        await Assert.That(result.GetName(0)).IsEqualTo(Entries);
        await Assert.That(result.GetName(1)).IsEqualTo(Labels);
        await Assert.That(result.GetValue(0, 0)).IsNull();
        await Assert.That(result.GetValue(0, 1)).IsNull();
        await Assert.That((KeyValuePair<object, object?>[])result.GetValue(1, 0)!).IsEmpty();
        await Assert.That((KeyValuePair<object, object?>[])result.GetValue(1, 1)!).IsEmpty();

        var entries = (KeyValuePair<object, object?>[])result.GetValue(PopulatedRow, 0)!;
        await Assert.That(entries.Length).IsEqualTo(EntryCount);
        await Assert.That(entries[0].Key).IsEqualTo(LongText);
        var value = (Dictionary<string, object?>)entries[0].Value!;
        await Assert.That(((byte[])value[Data]!).SequenceEqual(LongBytes)).IsTrue();
        var texts = (object?[])value[Texts]!;
        await Assert.That(texts.Length).IsEqualTo(ListCount);
        await Assert.That(texts[0]).IsEqualTo("short");
        await Assert.That(texts[1]).IsNull();
        await Assert.That(texts[2]).IsEqualTo(LongText);
        var blobs = (object?[])value[Blobs]!;
        await Assert.That(blobs.Length).IsEqualTo(ListCount);
        await Assert.That(((byte[])blobs[0]!).SequenceEqual(ShortBytes)).IsTrue();
        await Assert.That(blobs[1]).IsNull();
        await Assert.That(((byte[])blobs[2]!).SequenceEqual(LongBytes)).IsTrue();
        await Assert.That(entries[1].Key).IsEqualTo("null struct");
        await Assert.That(entries[1].Value).IsNull();
        await Assert.That(entries[2].Key).IsEqualTo("null fields");
        var nullFields = (Dictionary<string, object?>)entries[2].Value!;
        await Assert.That(nullFields[Data]).IsNull();
        await Assert.That(nullFields[Texts]).IsNull();
        await Assert.That(nullFields[Blobs]).IsNull();

        var labels = (KeyValuePair<object, object?>[])result.GetValue(PopulatedRow, 1)!;
        await Assert.That(labels.Length).IsEqualTo(LabelCount);
        await Assert.That(((byte[])labels[0].Key).SequenceEqual(LongBytes)).IsTrue();
        await Assert.That(labels[0].Value).IsEqualTo(LongText);
        await Assert.That(((byte[])labels[1].Key).SequenceEqual(ShortBytes)).IsTrue();
        await Assert.That(labels[1].Value).IsNull();
    }

    /// <summary>Creates managed nested data with rows outside the selected window.</summary>
    /// <returns>The imported source batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, ArrowNestedType> fields = new Dictionary<string, ArrowNestedType>
        {
            [Data] = ArrowNestedType.BinaryView(),
            [Texts] = ArrowNestedType.List(ArrowNestedType.Utf8View()),
            [Blobs] = ArrowNestedType.List(ArrowNestedType.BinaryView()),
        };
        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType>
        {
            [Entries] = ArrowNestedType.Map(ArrowNestedType.Utf8View(), ArrowNestedType.Struct(fields)),
            [Labels] = ArrowNestedType.Map(ArrowNestedType.BinaryView(), ArrowNestedType.Utf8View()),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Entries] = new KeyValuePair<object, object?>[] { new("prefix", null) }, [Labels] = null },
            new Dictionary<string, object?> { [Entries] = null, [Labels] = null },
            new Dictionary<string, object?> { [Entries] = Array.Empty<KeyValuePair<object, object?>>(), [Labels] = Array.Empty<KeyValuePair<object, object?>>() },
            new Dictionary<string, object?>
            {
                [Entries] = new KeyValuePair<object, object?>[]
                {
                    new(LongText, new Dictionary<string, object?> { [Data] = LongBytes, [Texts] = new object?[] { "short", null, LongText }, [Blobs] = new object?[] { ShortBytes, null, LongBytes } }),
                    new("null struct", null),
                    new("null fields", new Dictionary<string, object?> { [Data] = null, [Texts] = null, [Blobs] = null }),
                },
                [Labels] = new KeyValuePair<object, object?>[] { new(LongBytes, LongText), new(ShortBytes, null) },
            },
            new Dictionary<string, object?> { [Entries] = new KeyValuePair<object, object?>[] { new("suffix", null) }, [Labels] = null },
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }
}
