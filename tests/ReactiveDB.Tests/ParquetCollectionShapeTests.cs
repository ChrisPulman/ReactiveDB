// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collection compatibility shapes.</summary>
public sealed class ParquetCollectionShapeTests
{
    /// <summary>The map value name.</summary>
    private const string ValueName = "value";

    /// <summary>The map entry name.</summary>
    private const string Entries = "entries";

    /// <summary>The collection name.</summary>
    private const string Items = "items";

    /// <summary>The two-field count.</summary>
    private const int Two = 2;

    /// <summary>The list annotation.</summary>
    private const int Three = 3;

    /// <summary>Resolves canonical and historical list elements.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task Lists()
    {
        var shape = ParquetCollectionShape.Resolve([Row(Items, 0, 1, 1, Three), Row("list", 1, Two, 1), Row("element", Two, 1, 0, physical: 1)], 0);
        await Assert.That(shape!.Kind).IsEqualTo("list");
        await Assert.That(shape.RepeatedIndex).IsEqualTo(1);
        await Assert.That(shape.ElementIndex).IsEqualTo(Two);
        await Assert.That(shape.KeyIndex).IsNull();
        await Assert.That(shape.ValueIndex).IsNull();
        foreach (var name in new[] { "array", "items_tuple" })
        {
            shape = ParquetCollectionShape.Resolve([Row(Items, 0, 1, 1, Three), Row(name, 1, Two, 1), Row("x", Two, 0, 0, physical: 1)], 0);
            await Assert.That(shape!.ElementIndex).IsEqualTo(1);
        }

        shape = ParquetCollectionShape.Resolve([Row(Items, 0, 1, 1, Three), Row("x", 1, Two, 0, physical: 1)], 0);
        await Assert.That(shape!.ElementIndex).IsEqualTo(1);
    }

    /// <summary>Resolves maps and absent values.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task Maps()
    {
        foreach (var logical in new[] { 1, Two })
        {
            var shape = ParquetCollectionShape.Resolve([Row("m", 0, 1, 1, logical), Row(Entries, 1, Two, Two), Row("key", Two, 0, 0, physical: 1), Row(ValueName, Two, 1, 0, physical: 1)], 0);
            await Assert.That(shape!.Kind).IsEqualTo("map");
            await Assert.That(shape.KeyIndex).IsEqualTo(Two);
            await Assert.That(shape.ValueIndex).IsEqualTo(Three);
            await Assert.That(shape.ElementIndex).IsNull();
        }

        var keys = ParquetCollectionShape.Resolve([Row("m", 0, 0, 1, 1), Row(Entries, 1, Two, 1), Row("key", Two, 0, 0, physical: 1)], 0);
        await Assert.That(keys!.ValueIndex).IsNull();
        await Assert.That(ParquetCollectionShape.Resolve([Row("s", 0, 0, 0)], 0)).IsNull();
    }

    /// <summary>Distinguishes entry annotations from standalone maps.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task EntryAnnotations()
    {
        var outer = Row("m", 0, 1, 1, 1);
        var entry = Row(Entries, 1, Two, Two, Two);
        var key = Row("key", Two, 0, 0, physical: 1);
        var value = Row(ValueName, Two, 0, 0, physical: 1);
        await Assert.That(ParquetCollectionShape.Resolve([outer, entry, key, value], 1)).IsNull();
        await Assert.That(ParquetCollectionShape.Resolve([outer, entry, key, value], 0)!.ValueIndex).IsEqualTo(Three);
        var logical = Row(Items, 0, 1, 1) with { LogicalType = Three };
        await Assert.That(ParquetCollectionShape.Resolve([logical, Row("x", 1, Two, 0, physical: 1)], 0)!.Kind).IsEqualTo("list");
        var ordinary = outer with { ConvertedType = null };
        var standalone = entry with { Repetition = 1, ChildCount = 1 };
        var wrapper = Row("wrapper", Two, Two, 1);
        await Assert.That(ParquetCollectionShape.Resolve([ordinary, Row("sibling", 1, 0, 0), standalone, wrapper, key with { Depth = Three }], Two)!.Kind).IsEqualTo("map");
    }

    /// <summary>Rejects malformed collection structures.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task InvalidShapes()
    {
        ParquetSchemaRow[][] invalid =
        [
            [Row(Items, 0, 1, 0, Three)],
            [Row(Items, 0, 1, 1, Three, 1), Row("x", 1, Two, 0, physical: 1)],
            [Row(Items, 0, 1, 1, Three), Row("x", 1, 1, 0, physical: 1)],
            [Row(Items, 0, 1, 1, Three), Row("x", 1, Two, 0)],
            [Row("m", 0, 1, 1, 1), Row(Entries, 1, Two, 0, physical: 1)],
            [Row("m", 0, 1, 1, 1), Row(Entries, 1, Two, 0)],
            [Row("m", 0, 1, 1, 1), Row(Entries, 1, Two, 1), Row("key", Two, 1, 0, physical: 1)],
            [Row("m", 0, 1, 1, 1), Row(Entries, 1, Two, Two), Row("key", Two, 0, 0), Row(ValueName, Two, Two, 0)],
            [Row(Items, 0, 1, 1, Three)]
        ];
        foreach (var schema in invalid)
        {
            await Assert.ThrowsAsync<FormatException>(() =>
            {
                _ = ParquetCollectionShape.Resolve(schema, 0);
                return Task.CompletedTask;
            });
        }
    }

    /// <summary>Creates a compact schema row.</summary>
    /// <param name="name">The name.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="repetition">The repetition.</param>
    /// <param name="children">The child count.</param>
    /// <param name="converted">The annotation.</param>
    /// <param name="physical">The physical type.</param>
    /// <returns>The row.</returns>
    private static ParquetSchemaRow Row(string name, int depth, long repetition, long children, long? converted = null, long? physical = null) =>
        new(name, [name], depth, physical, null, repetition, children, null, null, converted, null, null);
}
