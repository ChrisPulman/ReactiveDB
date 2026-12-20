// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Overlapping identifier projections through list elements retain their independent shapes.</summary>
public sealed class ParquetIdListOverlapTests
{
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
            ParquetField.Struct("root",
            [
                ParquetField.Scalar("label", typeof(string)),
                ParquetField.List("items", ParquetField.Struct("element",
                [
                    ParquetField.Scalar("number", typeof(int)).WithFieldId(ChildId),
                    ParquetField.Scalar("note", typeof(string)),
                ]).WithFieldId(ElementId)).WithFieldId(ListId),
            ]).WithFieldId(RootId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { ["label"] = "kept", ["items"] = new object?[] { new Dictionary<string, object?> { ["number"] = 1, ["note"] = "first" }, null, new Dictionary<string, object?> { ["number"] = null, ["note"] = "last" } } } },
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { ["label"] = "empty", ["items"] = Array.Empty<object?>() } },
            new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { ["label"] = "null-list", ["items"] = null } },
            new Dictionary<string, object?> { ["root"] = null },
        ];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        var selected = new Dictionary<string, int> { ["whole"] = RootId, ["list"] = ListId, ["elements"] = ElementId, ["numbers"] = ChildId };
        var actual = await Parquet.ReadByFieldIdAsync(stream, selected, CancellationToken.None).ToArrayAsync();

        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(ParquetValueText.Render(actual[0]["whole"])).IsEqualTo("{label:kept,items:[{number:1,note:first},null,{number:null,note:last}]}");
        await Assert.That(ParquetValueText.Render(actual[0]["list"])).IsEqualTo("[{number:1,note:first},null,{number:null,note:last}]");
        await Assert.That(ParquetValueText.Render(actual[0]["elements"])).IsEqualTo("[{number:1,note:first},null,{number:null,note:last}]");
        await Assert.That(ParquetValueText.Render(actual[0]["numbers"])).IsEqualTo("[1,null,null]");
        await Assert.That(actual[0]["list"]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(actual[0]["elements"]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(actual[0]["numbers"]).IsTypeOf<ImmutableArray<object?>>();
        await Assert.That(ParquetValueText.Render(actual[1]["whole"])).IsEqualTo("{label:empty,items:[]}");
        await Assert.That(ParquetValueText.Render(actual[1]["list"])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[1]["elements"])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[1]["numbers"])).IsEqualTo("[]");
        await Assert.That(ParquetValueText.Render(actual[2]["whole"])).IsEqualTo("{label:null-list,items:null}");
        await Assert.That(actual[2]["list"]).IsNull();
        await Assert.That(actual[2]["elements"]).IsNull();
        await Assert.That(actual[2]["numbers"]).IsNull();
        await Assert.That(actual[3]["whole"]).IsNull();
        await Assert.That(actual[3]["list"]).IsNull();
        await Assert.That(actual[3]["elements"]).IsNull();
        await Assert.That(actual[3]["numbers"]).IsNull();
    }
}
