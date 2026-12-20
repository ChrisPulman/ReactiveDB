// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Overlapping identifier projections through list elements retain their independent shapes.</summary>
public sealed class ParquetIdListOverlapTests
{
    /// <summary>Fixture name for label.</summary>
    private const string LabelName = "label";

    /// <summary>Fixture name for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Fixture name for number.</summary>
    private const string NumberName = "number";

    /// <summary>Fixture name for elements.</summary>
    private const string ElementsName = "elements";

    /// <summary>Fixture name for numbers.</summary>
    private const string NumbersName = "numbers";

    /// <summary>Fixture name for whole.</summary>
    private const string WholeName = "whole";

    /// <summary>Identifier for the containing struct.</summary>
    private const int RootId = 10;

    /// <summary>Identifier for the list.</summary>
    private const int ListId = 11;

    /// <summary>Identifier for each list element struct.</summary>
    private const int ElementId = 12;

    /// <summary>Identifier for the selected child.</summary>
    private const int ChildId = 13;

    /// <summary>Whole selections retain siblings while descendant selections preserve repetition, nulls and empty lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadByFieldId_OverlappingListSelections_PreservesWholeAndDescendantValues()
    {
        ParquetField[] schema =
        [
            ParquetField.Struct(
            "root",
            [
                ParquetField.Scalar(LabelName, typeof(string)),
                ParquetField.List(ItemsName, ParquetField.Struct(
                "element",
                [
                    ParquetField.Scalar(NumberName, typeof(int)).WithFieldId(ChildId),
                    ParquetField.Scalar("note", typeof(string)),
                ]).WithFieldId(ElementId)).WithFieldId(ListId),
            ]).WithFieldId(RootId),
        ];
        object?[] samples =
        [
            new Dictionary<string, object?> { [NumberName] = 1, ["note"] = "first" },
            null,
            new Dictionary<string, object?> { [NumberName] = null, ["note"] = "last" },
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { [LabelName] = "kept", [ItemsName] = samples } },
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { [LabelName] = "empty", [ItemsName] = Array.Empty<object?>() } },
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { [LabelName] = "null-list", [ItemsName] = null } },
            new Dictionary<string, object?> { ["root"] = null },
        ];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        var selected = new Dictionary<string, int> { [WholeName] = RootId, ["list"] = ListId, [ElementsName] = ElementId, [NumbersName] = ChildId };
        var actual = await Parquet.ReadByFieldIdAsync(stream, selected, CancellationToken.None).ToArrayAsync();

        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(ParquetValueText.Render(actual[0][WholeName])).IsEqualTo("{label:kept,items:[{number:1,note:first},null,{number:null,note:last}]}");
        await Assert.That(ParquetValueText.Render(actual[0]["list"])).IsEqualTo("[{number:1,note:first},null,{number:null,note:last}]");
        await Assert.That(ParquetValueText.Render(actual[0][ElementsName])).IsEqualTo("[{number:1,note:first},null,{number:null,note:last}]");
        await Assert.That(ParquetValueText.Render(actual[0][NumbersName])).IsEqualTo("[1,null,null]");
        await Assert.That(actual[0]["list"]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(actual[0][ElementsName]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(actual[0][NumbersName]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(ParquetValueText.Render(actual[1][WholeName])).IsEqualTo("{label:empty,items:[]}");
        await Assert.That(ParquetValueText.Render(actual[1]["list"])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[1][ElementsName])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[1][NumbersName])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[2][WholeName])).IsEqualTo("{label:null-list,items:null}");
        await Assert.That(actual[2]["list"]).IsNull();
        await Assert.That(actual[2][ElementsName]).IsNull();
        await Assert.That(actual[2][NumbersName]).IsNull();
        await Assert.That(actual[3][WholeName]).IsNull();
        await Assert.That(actual[3]["list"]).IsNull();
        await Assert.That(actual[3][ElementsName]).IsNull();
        await Assert.That(actual[3][NumbersName]).IsNull();
    }
}
