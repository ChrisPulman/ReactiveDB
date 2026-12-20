// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Deep identifier projections retain mixed collection boundaries.</summary>
public sealed class ParquetIdMixedCollectionTests
{
    /// <summary>Deep scalar identity.</summary>
    private const int LeafId = 123;

    /// <summary>Projects lists from map values without selecting either container.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsListInsideMapValue()
    {
        ParquetField[] fields = [ParquetField.Map("source", ParquetField.Scalar("key", typeof(string)), ParquetField.List("value", ParquetField.Scalar("element", typeof(int)).WithFieldId(LeafId)))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["source"] = new Dictionary<string, object?> { ["first"] = new object?[] { 1, null }, ["empty"] = Array.Empty<object?>(), ["null"] = null, ["last"] = new object?[] { 1 } } },
            new Dictionary<string, object?> { ["source"] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { ["source"] = null },
        ];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var actual = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["deep"] = LeafId }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(actual)).IsEquivalentTo(new[] { "{deep:[[1,null],[],null,[1]]}", "{deep:[]}", "{deep:null}" });
    }

    /// <summary>Projects map values inside lists and preserves null and empty maps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsMapInsideList()
    {
        ParquetField[] fields = [ParquetField.List("source", ParquetField.Map("element", ParquetField.Scalar("key", typeof(string)), ParquetField.Scalar("value", typeof(int)).WithFieldId(LeafId)))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["source"] = new object?[] { new Dictionary<string, object?> { ["first"] = 1, ["second"] = null }, new Dictionary<string, object?>(), null, new Dictionary<string, object?> { ["last"] = 1 } } },
            new Dictionary<string, object?> { ["source"] = Array.Empty<object?>() },
            new Dictionary<string, object?> { ["source"] = null },
        ];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var actual = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["deep"] = LeafId }, default).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(actual)).IsEquivalentTo(new[] { "{deep:[[1,null],[],null,[1]]}", "{deep:[]}", "{deep:null}" });
    }
}
