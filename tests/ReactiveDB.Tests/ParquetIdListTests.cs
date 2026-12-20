// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Projects field identifiers through lists of nullable structs.</summary>
public sealed class ParquetIdListTests
{
    /// <summary>Fixture name for numbers.</summary>
    private const string NumbersName = "numbers";

    /// <summary>Fixture name for labels.</summary>
    private const string LabelsName = "labels";

    /// <summary>Fixture name for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Identifier for the list.</summary>
    private const int ListId = 10;

    /// <summary>Identifier for the first child.</summary>
    private const int NumberId = 11;

    /// <summary>Identifier for the second child.</summary>
    private const int TextId = 12;

    /// <summary>Number of projected aliases.</summary>
    private const int AliasCount = 2;

    /// <summary>Number of elements in the populated list.</summary>
    private const int ElementCount = 3;

    /// <summary>Value in the last populated element.</summary>
    private const int LastNumber = 7;

    /// <summary>Round-trips the three PARQUET-03 list shapes through both reader APIs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripsNullableIntegers()
    {
        ParquetField[] fields = [ParquetField.List(ItemsName, ParquetField.Scalar("element", typeof(int)).WithFieldId(NumberId))];
        IReadOnlyDictionary<string, object?>[] source =
        [
            new Dictionary<string, object?> { [ItemsName] = null },
            new Dictionary<string, object?> { [ItemsName] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [ItemsName] = new object?[] { null, LastNumber } },
        ];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(source.ToAsyncEnumerable(), fields, stream, default);
        var full = await Parquet.ReadAsync(stream, default).ToArrayAsync();
        var aliases = new Dictionary<string, int> { [ItemsName] = NumberId };
        var selected = await Parquet.ReadByFieldIdAsync(stream, aliases, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(full)).IsEquivalentTo(["{items:null}", "{items:[]}", "{items:[null,7]}"]);
        await Assert.That(ParquetValueText.RenderAll(selected)).IsEquivalentTo(ParquetValueText.RenderAll(full));
    }

    /// <summary>Projects a single child while preserving element order, nulls, and list boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsScalarChildThroughNullableList()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [NumbersName] = NumberId }, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ElementCount);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var numbers = (ImmutableArray<object?>)rows[0][NumbersName]!;
        await Assert.That(numbers.Length).IsEqualTo(ElementCount);
        await Assert.That(numbers[0]).IsEqualTo(1);
        await Assert.That(numbers[1]).IsNull();
        await Assert.That(numbers[2]).IsEqualTo(LastNumber);
        var empty = (ImmutableArray<object?>)rows[1][NumbersName]!;
        await Assert.That(empty.Length).IsEqualTo(0);
        await Assert.That(rows[2][NumbersName]).IsNull();
    }

    /// <summary>Projects sibling children independently in the same element order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsSiblingChildren()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [NumbersName] = NumberId, [LabelsName] = TextId }, default).ToArrayAsync();
        await Assert.That(rows[0].Count).IsEqualTo(AliasCount);
        var numbers = (ImmutableArray<object?>)rows[0][NumbersName]!;
        var labels = (ImmutableArray<object?>)rows[0][LabelsName]!;
        await Assert.That(numbers.Length).IsEqualTo(ElementCount);
        await Assert.That(labels.Length).IsEqualTo(ElementCount);
        await Assert.That(numbers[0]).IsEqualTo(1);
        await Assert.That(numbers[1]).IsNull();
        await Assert.That(numbers[2]).IsEqualTo(LastNumber);
        await Assert.That(labels[0]).IsEqualTo("first");
        await Assert.That(labels[1]).IsNull();
        await Assert.That(labels[2]).IsEqualTo("last");
        await Assert.That(((ImmutableArray<object?>)rows[1][NumbersName]!).Length).IsEqualTo(0);
        await Assert.That(((ImmutableArray<object?>)rows[1][LabelsName]!).Length).IsEqualTo(0);
        await Assert.That(rows[2][NumbersName]).IsNull();
        await Assert.That(rows[2][LabelsName]).IsNull();
    }

    /// <summary>Writes a nullable list with populated, empty and null rows.</summary>
    /// <returns>The written stream.</returns>
    private static async Task<MemoryStream> WriteFixtureAsync()
    {
        ParquetField[] fields =
        [
            ParquetField.List(ItemsName, ParquetField.Struct(
            "element",
            [
                ParquetField.Scalar("number", typeof(int)).WithFieldId(NumberId),
                ParquetField.Scalar("text", typeof(string)).WithFieldId(TextId),
            ])).WithFieldId(ListId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ItemsName] = new object?[] { Item(1, "first"), null, Item(LastNumber, "last") } },
            new Dictionary<string, object?> { [ItemsName] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [ItemsName] = null },
        ];
        var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        return stream;
    }

    /// <summary>Creates an element with both projected children.</summary>
    /// <param name="number">Numeric child.</param>
    /// <param name="text">Text child.</param>
    /// <returns>The element.</returns>
    private static Dictionary<string, object?> Item(int number, string text) => new() { ["number"] = number, ["text"] = text };
}
