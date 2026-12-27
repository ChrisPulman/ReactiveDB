// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks independently framed maps with dictionary encoded entry structs.</summary>
public sealed class ArrowDictionaryMapEntryTests
{
    /// <summary>Physical buffer alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Identifier of the entries dictionary.</summary>
    private const long EntriesId = 1;

    /// <summary>Identifier of the enclosing map dictionary.</summary>
    private const long MapId = 2;

    /// <summary>Identifier of the optional key dictionary.</summary>
    private const long KeyId = 3;

    /// <summary>Number of map rows covering empty, present and null values.</summary>
    private const int RowCount = 3;

    /// <summary>Fixture integer key.</summary>
    private const int KeyValue = 7;

    /// <summary>Fixture integer value.</summary>
    private const int ItemValue = 9;

    /// <summary>Signed dictionary index width in bits.</summary>
    private const int IntegerBits = 32;

    /// <summary>Number of buffers in a fixed-width scalar column.</summary>
    private const int ScalarBuffers = 2;

    /// <summary>Zero-based ordinal of the null map row.</summary>
    private const int NullRow = 2;

    /// <summary>Dictionary message header discriminator.</summary>
    private const byte DictionaryHeader = 2;

    /// <summary>Name of the scalar value field.</summary>
    private const string ValueColumn = "value";

    /// <summary>Reads empty, populated and null maps through direct and deferred entry resolution.</summary>
    /// <param name="deferred">Whether maps themselves are dictionary encoded.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsDictionaryEncodedEntries(bool deferred)
    {
        await using var stream = new MemoryStream(CreateStream(deferred, "valid"));
        var rows = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(((KeyValuePair<object, object?>[])rows[0]["map"]!).Length).IsEqualTo(0);
        var entries = (KeyValuePair<object, object?>[])rows[1]["map"]!;
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(KeyValue);
        await Assert.That(entries[0].Value).IsEqualTo(ItemValue);
        await Assert.That(rows[NullRow]["map"]).IsNull();
    }

    /// <summary>Rejects null dictionary entries and keys, including deferred map expansion.</summary>
    /// <param name="deferred">Whether maps themselves are dictionary encoded.</param>
    /// <param name="failure">The malformed dictionary dependency.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, "entry")]
    [Arguments(true, "entry")]
    [Arguments(false, "key")]
    [Arguments(true, "key")]
    [Arguments(true, "missing")]
    [Arguments(true, "index")]
    public async Task RejectsInvalidDictionaryEntries(bool deferred, string failure)
    {
        await using var stream = new MemoryStream(CreateStream(deferred, failure));
        await Assert.That(async () => await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects malformed map keys when copying already materialized nested values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullKeyDuringNestedCopy()
    {
        KeyValuePair<object, object?>[] entries = [new(null!, ItemValue)];
        await Assert.That(() => ArrowIpc.CopyNested(entries)).Throws<FormatException>();
    }

    /// <summary>Rejects a null dictionary value used as a key in an ordinary entries struct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDictionaryNullKeyInPlainEntries()
    {
        const byte structTag = 13;
        const byte mapTag = 17;
        const int childrenSlot = 5;
        const int encodingSlot = 4;
        var key = IntField("key", IntegerBits, false);
        key[encodingSlot] = Encoding(KeyId);
        var entries = Field("entries", structTag, false);
        entries[childrenSlot] = new[] { key, IntField(ValueColumn, IntegerBits, true) };
        var map = Field("map", mapTag, false);
        map[childrenSlot] = new[] { entries };
        var dictionary = DictionaryFrame(KeyId, Batch(1, [1, 1], [0, 1, Alignment, sizeof(int)]), new byte[Alignment * ScalarBuffers]);
        var body = new byte[Alignment * RowCount];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(sizeof(int)), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(Alignment * ScalarBuffers), ItemValue);
        var batch = Batch(1, [1, 0, 1, 0, 1, 0, 1, 0], [0, 0, 0, Alignment, 0, 0, 0, 0, Alignment, sizeof(int), 0, 0, Alignment * ScalarBuffers, sizeof(int)]);
        await using var stream = new MemoryStream([.. SchemaFrame(map), .. dictionary, .. BatchFrame(batch, body)]);
        await Assert.That(async () => await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Retains distinct dictionary values with signed short indices.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RoundTripsShortDictionaryIndices()
    {
        const int indexBits = 16;
        var schema = new Dictionary<string, ArrowNestedType> { [ValueColumn] = ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(int)), EntriesId, indexBits) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ValueColumn] = KeyValue },
            new Dictionary<string, object?> { [ValueColumn] = ItemValue },
        ];
        await using var stream = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None)).IsEqualTo((long)rows.Length);
        stream.Position = 0;
        var actual = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0][ValueColumn]).IsEqualTo(KeyValue);
        await Assert.That(actual[1][ValueColumn]).IsEqualTo(ItemValue);
    }

    /// <summary>Builds the schema and dictionary lifecycle without the production writer.</summary>
    /// <param name="deferred">Whether map values are deferred in a parent dictionary.</param>
    /// <param name="failure">Malformed dependency selector, or valid.</param>
    /// <returns>Complete IPC stream.</returns>
    private static byte[] CreateStream(bool deferred, string failure)
    {
        const byte structTag = 13;
        const byte mapTag = 17;
        const int childrenSlot = 5;
        const int encodingSlot = 4;
        var key = IntField("key", IntegerBits, false);
        if (failure == "key")
        {
            key[encodingSlot] = Encoding(KeyId);
        }

        var entries = Field("entries", structTag, false);
        entries[childrenSlot] = new[] { key, IntField(ValueColumn, IntegerBits, true) };
        entries[encodingSlot] = Encoding(EntriesId);
        var map = Field("map", mapTag, true);
        map[childrenSlot] = new[] { entries };
        if (deferred)
        {
            map[encodingSlot] = Encoding(MapId);
        }

        var bytes = new List<byte>(SchemaFrame(map));
        if (failure == "key")
        {
            bytes.AddRange(DictionaryFrame(KeyId, Batch(1, [1, 1], [0, 1, Alignment, sizeof(int)]), new byte[Alignment * ScalarBuffers]));
        }

        if (failure != "missing")
        {
            bytes.AddRange(EntryDictionaryFrame(failure));
        }

        var maps = new byte[Alignment * (RowCount + 1)];
        maps[0] = RowCount;
        BinaryPrimitives.WriteInt32LittleEndian(maps.AsSpan(Alignment + (sizeof(int) * NullRow)), 1);
        BinaryPrimitives.WriteInt32LittleEndian(maps.AsSpan(Alignment + (sizeof(int) * RowCount)), 1);
        maps[Alignment * RowCount] = failure == "index" ? (byte)1 : (byte)0;
        var mapBatch = Batch(RowCount, [RowCount, 1, 1, 0], [0, 1, Alignment, sizeof(int) * (RowCount + 1), 0, 0, Alignment * RowCount, sizeof(int)]);
        if (deferred)
        {
            bytes.AddRange(DictionaryFrame(MapId, mapBatch, maps));
            var indices = new byte[Alignment * ScalarBuffers];
            BinaryPrimitives.WriteInt32LittleEndian(indices.AsSpan(sizeof(int)), 1);
            BinaryPrimitives.WriteInt32LittleEndian(indices.AsSpan(sizeof(int) * NullRow), NullRow);
            bytes.AddRange(BatchFrame(Batch(RowCount, [RowCount, 0], [0, 0, 0, sizeof(int) * RowCount]), indices));
        }
        else
        {
            bytes.AddRange(BatchFrame(mapBatch, maps));
        }

        return bytes.ToArray();
    }

    /// <summary>Builds one entries struct dictionary with an optional malformed value.</summary>
    /// <param name="failure">Malformed dependency selector, or valid.</param>
    /// <returns>Framed dictionary message.</returns>
    private static byte[] EntryDictionaryFrame(string failure)
    {
        var body = new byte[Alignment * ScalarBuffers];
        BinaryPrimitives.WriteInt32LittleEndian(body, failure == "key" ? 0 : KeyValue);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(Alignment), ItemValue);
        var nullEntry = failure == "entry";
        var batch = Batch(1, [1, nullEntry ? 1 : 0, 1, 0, 1, 0], [0, nullEntry ? 1 : 0, 0, 0, 0, sizeof(int), 0, 0, Alignment, sizeof(int)]);
        if (nullEntry)
        {
            body[0] = 0;
        }

        return DictionaryFrame(EntriesId, batch, body);
    }

    /// <summary>Creates a signed integer dictionary index descriptor.</summary>
    /// <param name="id">Dictionary identifier.</param>
    /// <returns>Encoding metadata.</returns>
    private static SortedDictionary<int, object> Encoding(long id) => new() { [0] = id, [1] = new SortedDictionary<int, object> { [0] = IntegerBits, [1] = true } };

    /// <summary>Frames a dictionary value batch.</summary>
    /// <param name="id">Dictionary identifier.</param>
    /// <param name="batch">Physical batch layout.</param>
    /// <param name="body">Aligned physical buffers.</param>
    /// <returns>Dictionary message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] DictionaryFrame(long id, SortedDictionary<int, object> batch, byte[] body) =>
        Frame(Message(DictionaryHeader, new SortedDictionary<int, object> { [0] = id, [1] = batch }, body.Length), body);
}
