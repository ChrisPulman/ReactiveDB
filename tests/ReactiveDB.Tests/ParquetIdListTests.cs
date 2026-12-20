// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Projects field identifiers through lists of nullable structs.</summary>
public sealed class ParquetIdListTests
{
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

    /// <summary>Projects a single child while preserving element order, nulls, and list boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsScalarChildThroughNullableList()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["numbers"] = NumberId }, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ElementCount);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var numbers = (ImmutableArray<object?>)rows[0]["numbers"]!;
        await Assert.That(numbers.Length).IsEqualTo(ElementCount);
        await Assert.That(numbers[0]).IsEqualTo(1);
        await Assert.That(numbers[1]).IsNull();
        await Assert.That(numbers[2]).IsEqualTo(LastNumber);
        var empty = (ImmutableArray<object?>)rows[1]["numbers"]!;
        await Assert.That(empty.Length).IsEqualTo(0);
        await Assert.That(rows[2]["numbers"]).IsNull();
    }

    /// <summary>Projects sibling children independently in the same element order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsSiblingChildren()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["numbers"] = NumberId, ["labels"] = TextId }, default).ToArrayAsync();
        await Assert.That(rows[0].Count).IsEqualTo(AliasCount);
        var numbers = (ImmutableArray<object?>)rows[0]["numbers"]!;
        var labels = (ImmutableArray<object?>)rows[0]["labels"]!;
        await Assert.That(numbers.Length).IsEqualTo(ElementCount);
        await Assert.That(labels.Length).IsEqualTo(ElementCount);
        await Assert.That(numbers[0]).IsEqualTo(1);
        await Assert.That(numbers[1]).IsNull();
        await Assert.That(numbers[2]).IsEqualTo(LastNumber);
        await Assert.That(labels[0]).IsEqualTo("first");
        await Assert.That(labels[1]).IsNull();
        await Assert.That(labels[2]).IsEqualTo("last");
        await Assert.That(((ImmutableArray<object?>)rows[1]["numbers"]!).Length).IsEqualTo(0);
        await Assert.That(((ImmutableArray<object?>)rows[1]["labels"]!).Length).IsEqualTo(0);
        await Assert.That(rows[2]["numbers"]).IsNull();
        await Assert.That(rows[2]["labels"]).IsNull();
    }

    /// <summary>Writes a nullable list with populated, empty and null rows.</summary>
    /// <returns>The written stream.</returns>
    private static async Task<MemoryStream> WriteFixtureAsync()
    {
        ParquetField[] fields =
        [
            ParquetField.List("items", ParquetField.Struct("element",
            [
                ParquetField.Scalar("number", typeof(int)).WithFieldId(NumberId),
                ParquetField.Scalar("text", typeof(string)).WithFieldId(TextId),
            ])).WithFieldId(ListId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["items"] = new object?[] { Item(1, "first"), null, Item(LastNumber, "last") } },
            new Dictionary<string, object?> { ["items"] = Array.Empty<object?>() },
            new Dictionary<string, object?> { ["items"] = null },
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
