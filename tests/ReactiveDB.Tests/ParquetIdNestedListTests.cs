// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Identifier projection retains the shape of two nested list boundaries.</summary>
public sealed class ParquetIdNestedListTests
{
    /// <summary>Fixture name for matrix.</summary>
    private const string MatrixName = "matrix";

    /// <summary>Stable outer collection identifier.</summary>
    private const int OuterId = 41;

    /// <summary>Stable deepest scalar identifier.</summary>
    private const int ChildId = 43;

    /// <summary>Ordered sample value.</summary>
    private const int Sample = 7;

    /// <summary>Projects two list layers without flattening null elements or empty lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesNestedNullsAndEmpties()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["child"] = ChildId }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(rows)).IsEquivalentTo(
        [
            "{child:[[7,null],null,[],[null],[7]]}",
            "{child:[]}",
            "{child:null}",
        ]);
    }

    /// <summary>Reads the entire outer collection and its deepest child in one request.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesWholeOuterAndDeepestChildTogether()
    {
        await using var stream = await WriteFixtureAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["whole"] = OuterId, ["child"] = ChildId }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(rows)).IsEquivalentTo(
        [
            "{whole:[[7,null],null,[],[null],[7]],child:[[7,null],null,[],[null],[7]]}",
            "{whole:[],child:[]}",
            "{whole:null,child:null}",
        ]);
    }

    /// <summary>Writes real nested lists with nulls at both levels and empty collections.</summary>
    /// <returns>The readable fixture stream.</returns>
    private static async Task<MemoryStream> WriteFixtureAsync()
    {
        ParquetField[] fields =
        [
            ParquetField.List(MatrixName, ParquetField.List("element", ParquetField.Scalar("element", typeof(int)).WithFieldId(ChildId))).WithFieldId(OuterId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [MatrixName] = new object?[] { new object?[] { Sample, null }, null, Array.Empty<object?>(), new object?[] { null }, new object?[] { Sample } } },
            new Dictionary<string, object?> { [MatrixName] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [MatrixName] = null },
        ];
        var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        stream.Position = 0;
        return stream;
    }
}
