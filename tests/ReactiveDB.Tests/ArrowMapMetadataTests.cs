// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Validates independently encoded Arrow map schema metadata.</summary>
public sealed class ArrowMapMetadataTests
{
    /// <summary>Arrow Null union discriminator.</summary>
    private const byte NullTag = 1;

    /// <summary>Arrow Struct union discriminator.</summary>
    private const byte StructTag = 13;

    /// <summary>Arrow Map union discriminator.</summary>
    private const byte MapTag = 17;

    /// <summary>Field type descriptor slot.</summary>
    private const int TypeSlot = 3;

    /// <summary>Field children vector slot.</summary>
    private const int ChildrenSlot = 5;

    /// <summary>Integer fixture bit width.</summary>
    private const int IntegerBits = 32;

    /// <summary>Accepts a map with a non-nullable entries struct and key.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsValidMapSchemaAsync() =>
        await Assert.That(await ReadAsync(Map(Entries(false, Key(false), Value())))).IsEqualTo(0);

    /// <summary>Requires exactly one entries child on a map.</summary>
    /// <param name="count">Number of entries children.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(2)]
    public async Task RejectsInvalidMapChildCountAsync(int count)
    {
        var children = new SortedDictionary<int, object>[count];
        for (var index = 0; index < count; index++)
        {
            children[index] = Entries(false, Key(false), Value());
        }

        await Assert.That(() => ReadAsync(Map(children))).Throws<FormatException>();
    }

    /// <summary>Requires the entries child to be a struct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNonStructEntriesAsync() =>
        await Assert.That(static () => ReadAsync(Map(IntField("entries", IntegerBits, false)))).Throws<FormatException>();

    /// <summary>Requires the entries struct to be non-nullable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullableEntriesAsync() =>
        await Assert.That(static () => ReadAsync(Map(Entries(true, Key(false), Value())))).Throws<FormatException>();

    /// <summary>Requires exactly a key and a value inside the entries struct.</summary>
    /// <param name="count">Number of entries fields.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(3)]
    public async Task RejectsInvalidEntriesChildCountAsync(int count)
    {
        var children = new SortedDictionary<int, object>[count];
        for (var index = 0; index < count; index++)
        {
            children[index] = IntField($"field{index}", IntegerBits, false);
        }

        await Assert.That(() => ReadAsync(Map(Entries(false, children)))).Throws<FormatException>();
    }

    /// <summary>Requires the map key to be non-nullable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullableKeyAsync() =>
        await Assert.That(static () => ReadAsync(Map(Entries(false, Key(true), Value())))).Throws<FormatException>();

    /// <summary>Rejects a Null-typed key even when marked non-nullable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullTypedKeyAsync() =>
        await Assert.That(static () => ReadAsync(Map(Entries(false, Field("key", NullTag, false), Value())))).Throws<FormatException>();

    /// <summary>Requires a map type descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingMapDescriptorAsync()
    {
        var field = Map(Entries(false, Key(false), Value()));
        _ = field.Remove(TypeSlot);
        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Creates a map field with the supplied children.</summary>
    /// <param name="children">Map child fields.</param>
    /// <returns>Map field table.</returns>
    private static SortedDictionary<int, object> Map(params SortedDictionary<int, object>[] children)
    {
        var field = Field("map", MapTag, true);
        field[ChildrenSlot] = children;
        return field;
    }

    /// <summary>Creates an entries struct with the supplied children.</summary>
    /// <param name="nullable">Whether entries can be null.</param>
    /// <param name="children">Entries child fields.</param>
    /// <returns>Entries field table.</returns>
    private static SortedDictionary<int, object> Entries(bool nullable, params SortedDictionary<int, object>[] children)
    {
        var field = Field("entries", StructTag, nullable);
        field[ChildrenSlot] = children;
        return field;
    }

    /// <summary>Creates an integer key.</summary>
    /// <param name="nullable">Whether the key can be null.</param>
    /// <returns>Key field table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SortedDictionary<int, object> Key(bool nullable) => IntField("key", IntegerBits, nullable);

    /// <summary>Creates a nullable integer value.</summary>
    /// <returns>Value field table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SortedDictionary<int, object> Value() => IntField("value", IntegerBits, true);

    /// <summary>Consumes a schema-only fixture through the public reader.</summary>
    /// <param name="field">Root field fixture.</param>
    /// <returns>The number of rows read.</returns>
    private static async Task<int> ReadAsync(SortedDictionary<int, object> field)
    {
        await using var stream = new MemoryStream(SchemaFrame(field));
        return (await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Count;
    }
}
