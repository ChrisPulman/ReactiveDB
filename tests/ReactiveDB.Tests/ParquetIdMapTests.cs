// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Map descendant identities preserve entry order and nullable collection shapes.</summary>
public sealed class ParquetIdMapTests
{
    /// <summary>Fixture name for renamed_map.</summary>
    private const string RenamedMapName = "renamed_map";

    /// <summary>Stable key identity.</summary>
    private const int KeyId = 41;

    /// <summary>Stable value identity.</summary>
    private const int ValueId = 42;

    /// <summary>Stable map identity.</summary>
    private const int MapId = 43;

    /// <summary>Sample value deliberately unrelated to entry order.</summary>
    private const int SampleValue = 19;

    /// <summary>Projects keys and values separately or together without changing entry order.</summary>
    /// <param name="keys">Whether to select keys.</param>
    /// <param name="values">Whether to select values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task ProjectsScalarMapEntries(bool keys, bool values)
    {
        await using var stream = await WriteFixtureAsync();
        var projection = new Dictionary<string, int>();
        if (keys)
        {
            projection.Add("selected_keys", KeyId);
        }

        if (values)
        {
            projection.Add("selected_values", ValueId);
        }

        var rows = await Parquet.ReadByFieldIdAsync(stream, projection, default).ToArrayAsync();
        foreach (var alias in projection.Keys)
        {
            await Assert.That(rows[0][alias] is ImmutableArray<object?>).IsTrue();
            await Assert.That(ParquetValueText.Render(rows[0][alias])).IsEqualTo(alias == "selected_keys" ? "[z,a,m]" : "[19,null,1]");
            await Assert.That(rows[1][alias] is ImmutableArray<object?>).IsTrue();
            await Assert.That(ParquetValueText.Render(rows[1][alias])).IsEqualTo("[]");
            await Assert.That(rows[2][alias]).IsNull();
        }
    }

    /// <summary>Whole map and descendant aliases retain their distinct public shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsWholeMapAlongsideDescendants()
    {
        await using var stream = await WriteFixtureAsync();
        var projection = new Dictionary<string, int> { ["whole"] = MapId, ["keys"] = KeyId, ["values"] = ValueId };
        var rows = await Parquet.ReadByFieldIdAsync(stream, projection, default).ToArrayAsync();
        await Assert.That(ParquetValueText.Render(rows[0])).IsEqualTo("{whole:map[z:19,a:null,m:1],keys:[z,a,m],values:[19,null,1]}");
        await Assert.That(ParquetValueText.Render(rows[1])).IsEqualTo("{whole:map[],keys:[],values:[]}");
        await Assert.That(ParquetValueText.Render(rows[2])).IsEqualTo("{whole:null,keys:null,values:null}");
    }

    /// <summary>Writes ordered populated, empty and null maps through the public writer.</summary>
    /// <returns>A readable fixture stream.</returns>
    private static async Task<MemoryStream> WriteFixtureAsync()
    {
        ParquetField[] fields =
        [
            ParquetField.Map(
                RenamedMapName,
                ParquetField.Scalar("key", typeof(string)).WithFieldId(KeyId),
                ParquetField.Scalar("value", typeof(int)).WithFieldId(ValueId)).WithFieldId(MapId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [RenamedMapName] = new Dictionary<string, object?> { ["z"] = SampleValue, ["a"] = null, ["m"] = 1 } },
            new Dictionary<string, object?> { [RenamedMapName] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { [RenamedMapName] = null },
        ];
        var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        return stream;
    }
}
