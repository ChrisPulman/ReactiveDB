// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Independent level fixtures for recursive row reconstruction.</summary>
public sealed class ParquetNestedRowsTests
{
    /// <summary>Repeated identifier and two-item count.</summary>
    private const int Two = 2;

    /// <summary>Three-item count.</summary>
    private const int Three = 3;

    /// <summary>Outer repeated group name.</summary>
    private const string Outer = "outer";

    /// <summary>Inner repeated group name.</summary>
    private const string Inner = "inner";

    /// <summary>Repeated map entry name.</summary>
    private const string Entries = "entries";

    /// <summary>Checks absent optional groups, empty repeated fields, and sibling alignment.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructsAndRepeatedSiblings()
    {
        var schema = new[]
        {
            Row("root", [], null, 0, 1),
            Row("g", ["g"], null, 1, Two),
            Row("x", ["g", "x"], 1, Two, 0),
            Row("y", ["g", "y"], 1, 1, 0),
        };
        var rows = ParquetNestedRows.Create(
            schema,
            [new([0, 1, 0, 0], [Two, Two, 1, 0], [1, Two, null, null]), new([0, 0, 0], [Two, 1, 0], ["yes", null, null])],
            Three,
            default);
        var first = (IReadOnlyDictionary<string, object?>)rows[0]["g"]!;
        await Assert.That(((ImmutableArray<object?>)first["x"]!).SequenceEqual([1, Two])).IsTrue();
        await Assert.That(first["y"]).IsEqualTo("yes");
        var empty = (IReadOnlyDictionary<string, object?>)rows[1]["g"]!;
        await Assert.That(((ImmutableArray<object?>)empty["x"]!).Length).IsEqualTo(0);
        await Assert.That(empty["y"]).IsNull();
        await Assert.That(rows[Two]["g"]).IsNull();
        await Assert.That(ParquetNestedRows.Create([Row("r", [], null, 0, 0)], [], 1, default)[0].Count).IsEqualTo(0);
        await Assert.That(ParquetNestedRows.Create(schema, [new([], [], []), new([], [], [])], 0, default).Length).IsEqualTo(0);
    }

    /// <summary>Checks recursive repeated groups with different child cardinalities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveGroups()
    {
        var schema = Nested();
        var rows = ParquetNestedRows.Create(
            schema,
            [new([0, Two, 1], [Two, Two, 1], [1, Two, null]), new([0, 1], [1, 1], ["a", "b"])],
            1,
            default);
        var outer = (ImmutableArray<object?>)rows[0][Outer]!;
        var first = (IReadOnlyDictionary<string, object?>)outer[0]!;
        var second = (IReadOnlyDictionary<string, object?>)outer[1]!;
        await Assert.That(((ImmutableArray<object?>)first[Inner]!).SequenceEqual([1, Two])).IsTrue();
        await Assert.That(((ImmutableArray<object?>)second[Inner]!).Length).IsEqualTo(0);
        await Assert.That(first.Keys.SequenceEqual([Inner, "name"])).IsTrue();
        await Assert.That(first["name"]).IsEqualTo("a");
        await Assert.That(second["name"]).IsEqualTo("b");
    }

    /// <summary>Rejects malformed columns and inconsistent ancestors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidColumns()
    {
        ParquetSchemaRow[] schema = [Row("r", [], null, 0, 1), Row("x", ["x"], 1, 1, 0)];
        await Assert.That(() => ParquetNestedRows.Create(schema, null!, 0, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetNestedRows.Create(null!, [], 0, default)).Throws<ArgumentNullException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [], -1, default)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [], 0, new(true))).Throws<OperationCanceledException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [], 0, default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [null!], 0, default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [new([], [], null!)], 0, default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [new([0], [0], [])], 1, default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [new([0], [0], [1])], 1, default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(schema, [new([0], [1], [null])], 1, default)).Throws<FormatException>();
        var nested = Nested();
        await Assert.That(() => ParquetNestedRows.Create(
            nested,
            [new([0, 1], [1, 1], [null, null]), new([0], [1], [1])],
            1,
            default)).Throws<FormatException>();
        await Assert.That(() => ParquetNestedRows.Create(
            nested,
            [new([0], [1], [null]), new([0, 1], [1, 1], [1, Two])],
            1,
            default)).Throws<FormatException>();
        var optional = new[]
        {
            Row("r", [], null, 0, 1), Row("g", ["g"], null, 1, Two),
            Row("a", ["g", "a"], 1, 1, 0), Row("b", ["g", "b"], 1, 1, 0),
        };
        await Assert.That(() => ParquetNestedRows.Create(
            optional,
            [new([0], [0], [null]), new([0], [1], [null])],
            1,
            default)).Throws<FormatException>();
    }

    /// <summary>Distinguishes null, empty, null element, and non-null list element.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LogicalLists()
    {
        var list = new[]
        {
            Row("r", [], null, 0, 1), Row("l", ["l"], null, 1, 1) with { LogicalType = Three },
            Row("list", ["l", "list"], null, Two, 1), Row("element", ["l", "list", "element"], 1, 1, 0),
        };
        const int rowCount = 4;
        var rows = ParquetNestedRows.Create(list, [new([0, 0, 0, 0], [0, 1, Two, Three], [null, null, null, "v"])], rowCount, default);
        await Assert.That(rows[0]["l"]).IsNull();
        await Assert.That(((ImmutableArray<object?>)rows[1]["l"]!).Length).IsEqualTo(0);
        await Assert.That(((ImmutableArray<object?>)rows[Two]["l"]!)[0]).IsNull();
        await Assert.That(((ImmutableArray<object?>)rows[Three]["l"]!)[0]).IsEqualTo("v");
        var legacy = new[]
        {
            Row("r", [], null, 0, 1), Row("l", ["l"], null, 0, 1) with { ConvertedType = Three },
            Row("item", ["l", "item"], 1, Two, 0),
        };
        var value = ParquetNestedRows.Create(legacy, [new([0, 1], [1, 1], ["a", "b"])], 1, default)[0]["l"];
        await Assert.That(((ImmutableArray<object?>)value!).SequenceEqual(["a", "b"])).IsTrue();
    }

    /// <summary>Materializes ordered maps and rejects duplicate keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LogicalMaps()
    {
        var map = new[]
        {
            Row("r", [], null, 0, 1), Row("m", ["m"], null, 1, 1) with { LogicalType = Two },
            Row(Entries, ["m", Entries], null, Two, Two),
            Row("k", ["m", Entries, "k"], 1, 0, 0), Row("v", ["m", Entries, "v"], 1, 1, 0),
        };
        var rows = ParquetNestedRows.Create(
            map,
            [new([0, 1, 0, 0], [Two, Two, 1, 0], ["a", "b", null, null]), new([0, 1, 0, 0], [Three, Two, 1, 0], [1, null, null, null])],
            Three,
            default);
        var result = (SqlMap)rows[0]["m"]!;
        await Assert.That(result[0].Key).IsEqualTo("a");
        await Assert.That(result[0].Value).IsEqualTo(1);
        await Assert.That(result[1].Key).IsEqualTo("b");
        await Assert.That(result[1].Value).IsNull();
        await Assert.That(((SqlMap)rows[1]["m"]!).Count).IsEqualTo(0);
        await Assert.That(rows[Two]["m"]).IsNull();
        await Assert.That(() => ParquetNestedRows.Create(
            map,
            [new([0, 1], [Two, Two], ["a", "a"]), new([0, 1], [Two, Two], [null, null])],
            1,
            default)).Throws<FormatException>();
        var nullValues = (SqlMap)ParquetNestedRows.Create(
            map,
            [new([0, 1], [Two, Two], ["b", "a"]), new([0, 1], [Two, Two], [null, null])],
            1,
            default)[0]["m"]!;
        await Assert.That(nullValues[0].Key).IsEqualTo("b");
        await Assert.That(nullValues[1].Key).IsEqualTo("a");
        await Assert.That(nullValues[0].Value).IsNull();
        await Assert.That(nullValues[1].Value).IsNull();
        map = map[..^1];
        map[Two] = map[Two] with { ChildCount = 1 };
        var keyRows = ParquetNestedRows.Create(map, [new([0, 1, 1, 0, 0], [Two, Two, Two, 1, 0], ["b", "a", "b", null, null])], Three, default);
        await Assert.That(((ImmutableArray<object?>)keyRows[0]["m"]!).SequenceEqual(["b", "a", "b"])).IsTrue();
        await Assert.That(((ImmutableArray<object?>)keyRows[1]["m"]!).Length).IsEqualTo(0);
        await Assert.That(keyRows[Two]["m"]).IsNull();
        await Assert.That(() => ParquetNestedRows.Create(map, [new([0], [Two], [null])], 1, default)).Throws<FormatException>();
        map[Three] = map[Three] with { Repetition = 1 };
        await Assert.That(() => ParquetNestedRows.Create(map, [new([], [], [])], 0, default)).Throws<FormatException>();
    }

    /// <summary>Builds an independent two-level repeated schema.</summary>
    /// <returns>Preorder schema.</returns>
    private static ParquetSchemaRow[] Nested() =>
    [
        Row("r", [], null, 0, 1), Row(Outer, [Outer], null, Two, Two),
        Row(Inner, [Outer, Inner], 1, Two, 0), Row("name", [Outer, "name"], 1, 0, 0),
    ];

    /// <summary>Builds a physical schema row.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="path">Exact field path.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="repetition">Repetition identifier.</param>
    /// <param name="children">Child count.</param>
    /// <returns>The row.</returns>
    private static ParquetSchemaRow Row(string name, string[] path, long? physical, long repetition, long children) =>
        new(name, path, path.Length, physical, null, repetition, children, null, null, null, null, null);
}
