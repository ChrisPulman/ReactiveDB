// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Checks independently encoded sorted maps and mandatory child validity.</summary>
public sealed class ArrowMapSortedTests
{
    /// <summary>Arrow Map union discriminator.</summary>
    private const byte MapTag = 17;

    /// <summary>Arrow Struct union discriminator.</summary>
    private const byte StructTag = 13;

    /// <summary>Field type descriptor slot.</summary>
    private const int TypeSlot = 3;

    /// <summary>Field children vector slot.</summary>
    private const int ChildrenSlot = 5;

    /// <summary>Map descriptor sorted-keys slot.</summary>
    private const int KeysSortedSlot = 0;

    /// <summary>Integer bit width.</summary>
    private const int IntegerBits = 32;

    /// <summary>Entry struct validity byte offset.</summary>
    private const int EntryValidityOffset = 8;

    /// <summary>Key validity byte offset.</summary>
    private const int KeyValidityOffset = 16;

    /// <summary>Key data byte offset.</summary>
    private const int KeyDataOffset = 24;

    /// <summary>Value data byte offset.</summary>
    private const int ValueDataOffset = 32;

    /// <summary>Padded fixture body byte length.</summary>
    private const int BodyLength = 40;

    /// <summary>Independent map field name.</summary>
    private const string MapName = "sorted_lookup";

    /// <summary>Independent entry struct field name.</summary>
    private const string EntriesName = "lookup_pairs";

    /// <summary>Independent key field name.</summary>
    private const string KeyName = "identifier";

    /// <summary>Independent value field name.</summary>
    private const string ValueName = "quantity";

    /// <summary>Preserves sorted metadata, custom child names and nonnullable child flags.</summary>
    /// <param name="file">Whether managed export uses file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreservesSortedMapMetadataAsync(bool file)
    {
        await using var input = new MemoryStream(CreateFixture(false, false));
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        await VerifyMetadataAsync(batch);
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteFileAsync(batch, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(batch, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(1L);
        output.Position = 0;
        var result = file
            ? await ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None).SingleAsync()
            : await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await VerifyMetadataAsync(result);
    }

    /// <summary>Rejects null entry structs and null keys even when the outer map is valid.</summary>
    /// <param name="entryNull">Whether the entry validity declares a null.</param>
    /// <param name="keyNull">Whether the key validity declares a null.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task RejectsNullEntriesOrKeysAsync(bool entryNull, bool keyNull)
    {
        await using var input = new MemoryStream(CreateFixture(entryNull, keyNull));
        await Assert.That(async () => await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks the schema flags independently of logical value materialization.</summary>
    /// <param name="batch">Imported managed batch.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyMetadataAsync(ArrowManagedBatch batch)
    {
        await Assert.That(batch.Fields[0].Name).IsEqualTo(MapName);
        await Assert.That(batch.Fields[0].Nested!.KeysSorted).IsTrue();
        var entries = batch.Fields[0].Nested!.Children[0];
        await Assert.That(entries.Name).IsEqualTo(EntriesName);
        await Assert.That(entries.Nullable).IsFalse();
        var children = entries.Nested!.Children;
        await Assert.That(children[0].Name).IsEqualTo(KeyName);
        await Assert.That(children[0].Nullable).IsFalse();
        await Assert.That(children[1].Name).IsEqualTo(ValueName);
        await Assert.That(children[1].Nullable).IsFalse();
    }

    /// <summary>Builds a one-entry map without relying on the production Arrow writer.</summary>
    /// <param name="entryNull">Whether the entry struct is null.</param>
    /// <param name="keyNull">Whether the key is null.</param>
    /// <returns>Complete stream bytes.</returns>
    private static byte[] CreateFixture(bool entryNull, bool keyNull)
    {
        var entries = Field(EntriesName, StructTag, false);
        entries[ChildrenSlot] = new[] { IntField(KeyName, IntegerBits, false), IntField(ValueName, IntegerBits, false) };
        var map = Field(MapName, MapTag, false);
        map[TypeSlot] = new SortedDictionary<int, object> { [KeysSortedSlot] = true };
        map[ChildrenSlot] = new[] { entries };
        var body = new byte[BodyLength];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(sizeof(int)), 1);
        body[EntryValidityOffset] = entryNull ? (byte)0 : (byte)1;
        body[KeyValidityOffset] = keyNull ? (byte)0 : (byte)1;
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(KeyDataOffset), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(ValueDataOffset), 1);
        var header = Batch(
            1,
            [1, 0, 1, entryNull ? 1 : 0, 1, keyNull ? 1 : 0, 1, 0],
            [0, 0, 0, EntryValidityOffset, EntryValidityOffset, 1, KeyValidityOffset, 1, KeyDataOffset, sizeof(int), ValueDataOffset, 0, ValueDataOffset, sizeof(int)]);
        return [.. SchemaFrame(map), .. BatchFrame(header, body)];
    }
}
