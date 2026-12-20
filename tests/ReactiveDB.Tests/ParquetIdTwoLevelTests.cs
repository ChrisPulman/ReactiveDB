// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks historical two-level LIST structs after physical sibling pruning.</summary>
public sealed class ParquetIdTwoLevelTests
{
    /// <summary>Verifies a retained child remains a struct member in each repetition.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task SelectedChildRetainsRepeatedStructShape()
    {
        const int repeated = 2;
        const int listAnnotation = 3;
        const int first = 17;
        const int second = 29;
        ParquetSchemaRow[] schema =
        [
            new("root", [], 0, null, null, 0, 1, null, null, null, null, null),
            new("items", ["items"], 1, null, null, 0, 1, null, null, listAnnotation, null, null),
            new("array", ["items", "array"], repeated, null, null, repeated, repeated, null, null, null, null, null),
            new("chosen", ["items", "array", "chosen"], listAnnotation, 1, null, 0, 0, null, null, null, null, null),
            new("other", ["items", "array", "other"], listAnnotation, 1, null, 0, 0, null, null, null, null, null),
        ];
        var whole = ParquetNestedRows.Create(schema, [new([0, 1], [1, 1], [first, second]), new([0, 1], [1, 1], [second, first])], 1, default);
        var original = (ImmutableArray<object?>)whole[0]["items"]!;
        await Assert.That(original.Length).IsEqualTo(repeated);
        schema = schema[..^1];
        schema[repeated] = schema[repeated] with { ChildCount = 1 };
        var rows = ParquetNestedRows.Create(schema, [new([0, 1], [1, 1], [first, second])], 1, default);
        var items = (ImmutableArray<object?>)rows[0]["items"]!;
        await Assert.That(items.Length).IsEqualTo(repeated);
        var left = (IReadOnlyDictionary<string, object?>)items[0]!;
        var right = (IReadOnlyDictionary<string, object?>)items[1]!;
        await Assert.That(left.Count).IsEqualTo(1);
        await Assert.That(left["chosen"]).IsEqualTo(first);
        await Assert.That(right["chosen"]).IsEqualTo(second);
    }
}
