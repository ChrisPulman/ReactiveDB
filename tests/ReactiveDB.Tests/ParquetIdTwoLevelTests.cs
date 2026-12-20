// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks historical two-level LIST structs after physical sibling pruning.</summary>
public sealed class ParquetIdTwoLevelTests
{
    /// <summary>Fixture name for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Fixture name for entries.</summary>
    private const string EntriesName = "entries";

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
            new(ItemsName, [ItemsName], 1, null, null, 0, 1, null, null, listAnnotation, null, null),
            new(EntriesName, [ItemsName, EntriesName], repeated, null, null, repeated, repeated, null, null, null, null, null),
            new("chosen", [ItemsName, EntriesName, "chosen"], listAnnotation, 1, null, 0, 0, null, null, null, null, null),
            new("other", [ItemsName, EntriesName, "other"], listAnnotation, 1, null, 0, 0, null, null, null, null, null),
        ];
        var whole = ParquetNestedRows.Create(schema, [new([0, 1], [1, 1], [first, second]), new([0, 1], [1, 1], [second, first])], 1, default);
        var original = (ImmutableArray<object?>)whole[0][ItemsName]!;
        await Assert.That(original.Length).IsEqualTo(repeated);
        const int childIndex = 3;
        var plan = ParquetNestedPlan.Create(schema, default);
        var projection = Parquet.CreateIdentifierProjection([.. schema], plan, [false, false, false, true, false], out var paths);
        var rows = ParquetNestedRows.Create(projection.Schema, [new([0, 1], [1, 1], [first, second])], 1, default);
        var bindings = new Dictionary<string, IReadOnlyList<string>> { ["output"] = paths.Path(childIndex) };
        var row = Parquet.ProjectIdentifierRow(rows[0], bindings, default);
        var values = (ImmutableArray<object?>)row["output"]!;
        await Assert.That(values.Length).IsEqualTo(repeated);
        await Assert.That(values[0]).IsEqualTo(first);
        await Assert.That(values[1]).IsEqualTo(second);
    }
}
