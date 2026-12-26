// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Projects field identifiers from a file that another writer produced.</summary>
public sealed class ParquetIdFixtureTests
{
    /// <summary>File with lists and a map.</summary>
    private const string Collections = "identifiers.parquet";

    /// <summary>Output name of a projected value.</summary>
    private const string Alias = "projected";

    /// <summary>List of structs.</summary>
    private const int ItemsId = 10;

    /// <summary>Integer in the struct.</summary>
    private const int NumberId = 11;

    /// <summary>Integer below two lists.</summary>
    private const int CellId = 21;

    /// <summary>Whole map.</summary>
    private const int MapId = 30;

    /// <summary>Map key.</summary>
    private const int KeyId = 31;

    /// <summary>Map value.</summary>
    private const int ValueId = 32;

    /// <summary>Keeps null, empty and populated collections for each selected descendant.</summary>
    /// <param name="id">Selected identifier.</param>
    /// <param name="expected">Third row.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(NumberId, "[null,7]")]
    [Arguments(CellId, "[[1,null],[],null]")]
    [Arguments(KeyId, "[a,b]")]
    [Arguments(ValueId, "[1,2]")]
    public async Task ProjectsDescendants(int id, string expected)
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync(Collections);
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [Alias] = id }, default).ToArrayAsync();
        await Assert.That(string.Join('|', ParquetValueText.RenderAll(rows))).IsEqualTo($"{{projected:null}}|{{projected:[]}}|{{projected:{expected}}}");
    }

    /// <summary>Returns a whole list and a whole map beside their descendants under exact aliases.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ProjectsWholeCollectionsWithDescendants()
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync(Collections);
        var projection = new Dictionary<string, int> { ["Whole"] = ItemsId, ["whole"] = NumberId, ["map"] = MapId, ["keys"] = KeyId };
        var rows = await Parquet.ReadByFieldIdAsync(stream, projection, default).ToArrayAsync();
        await Assert.That(ParquetValueText.Render(rows[^1])).IsEqualTo("{Whole:[null,{number:7,label:seven}],whole:[null,7],map:map[a:1,b:2],keys:[a,b]}");
        await Assert.That(rows[^1]["map"]).IsTypeOf<SqlMap>();
    }

    /// <summary>Does not read the other side of the map, even when that chunk cannot be read.</summary>
    /// <param name="id">Selected identifier.</param>
    /// <param name="denied">Leaf that must not be read.</param>
    /// <param name="expected">Third row.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(KeyId, "value", "[a,b]")]
    [Arguments(ValueId, "key", "[1,2]")]
    public async Task SkipsOppositeMapLeaf(int id, string denied, string expected)
    {
        await using var source = await ParquetMatrixFixtures.OpenAsync(Collections);
        await using var guarded = await ParquetDeniedChunkStream.CreateAsync(source, denied);
        var rows = await Parquet.ReadByFieldIdAsync(guarded, new Dictionary<string, int> { [Alias] = id }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.Render(rows[^1][Alias])).IsEqualTo(expected);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(guarded, new Dictionary<string, int> { [Alias] = MapId }, default).ToArrayAsync())
            .Throws<IOException>();
    }

    /// <summary>Reports absent and duplicate identifiers with their own exceptions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsAbsentAndDuplicateIdentifiers()
    {
        const int absent = 99;
        const int duplicate = 5;
        await using var stream = await ParquetMatrixFixtures.OpenAsync(Collections);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [Alias] = absent }, default).ToArrayAsync())
            .Throws<KeyNotFoundException>();
        await using var repeated = await ParquetMatrixFixtures.OpenAsync("duplicate-identifiers.parquet");
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(repeated, new Dictionary<string, int> { [Alias] = duplicate }, default).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Observes cancellation between two rows and leaves the stream open.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancelsDuringEnumeration()
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync(Collections);
        using var cancellation = new CancellationTokenSource();
        await using var rows = Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [Alias] = KeyId }, cancellation.Token).GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
