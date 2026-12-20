// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Overlapping map identifiers retain whole maps and ordered descendant arrays.</summary>
public sealed class ParquetIdMapOverlapTests
{
    /// <summary>Fixture name for attributes.</summary>
    private const string AttributesName = "attributes";

    /// <summary>Fixture name for label.</summary>
    private const string LabelName = "label";

    /// <summary>Whole map identifier.</summary>
    private const int MapId = 101;

    /// <summary>Map key identifier.</summary>
    private const int KeyId = 102;

    /// <summary>Map value struct identifier.</summary>
    private const int ValueId = 103;

    /// <summary>Nested struct field identifier.</summary>
    private const int LeafId = 104;

    /// <summary>Projects overlapping aliases while preserving null values and entry order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesWholeMapAndOrderedDescendants()
    {
        ParquetField[] fields =
        [
            ParquetField.Map(
                AttributesName,
                ParquetField.Scalar("key", typeof(string)).WithFieldId(KeyId),
                ParquetField.Struct("value", [ParquetField.Scalar(LabelName, typeof(string)).WithFieldId(LeafId)]).WithFieldId(ValueId)).WithFieldId(MapId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                [AttributesName] = new Dictionary<string, object?>
                {
                    ["z"] = new Dictionary<string, object?> { [LabelName] = "last" },
                    ["a"] = null,
                    ["m"] = new Dictionary<string, object?> { [LabelName] = null },
                },
            },
            new Dictionary<string, object?> { [AttributesName] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { [AttributesName] = null },
        ];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var aliases = new Dictionary<string, int> { ["whole"] = MapId, ["keys"] = KeyId, ["values"] = ValueId, ["labels"] = LeafId };
        var actual = await Parquet.ReadByFieldIdAsync(stream, aliases, default).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0]["whole"] is SqlMap).IsTrue();
        await Assert.That(actual[0]["keys"] is ImmutableArray<object?>).IsTrue();
        await Assert.That(actual[0]["values"] is ImmutableArray<object?>).IsTrue();
        await Assert.That(actual[0]["labels"] is ImmutableArray<object?>).IsTrue();
        const string expected = "{whole:map[z:{label:last},a:null,m:{label:null}],keys:[z,a,m],values:[{label:last},null,{label:null}],labels:[last,null,null]}";
        await Assert.That(ParquetValueText.Render(actual[0])).IsEqualTo(expected);
        await Assert.That(ParquetValueText.Render(actual[1])).IsEqualTo("{whole:map[],keys:[],values:[],labels:[]}");
        await Assert.That(ParquetValueText.Render(actual[2])).IsEqualTo("{whole:null,keys:null,values:null,labels:null}");
    }
}
