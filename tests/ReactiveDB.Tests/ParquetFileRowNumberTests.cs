// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Parquet virtual file row numbers preserve physical positions.</summary>
public sealed class ParquetFileRowNumberTests
{
    /// <summary>The physical list column.</summary>
    private const string Items = "items";

    /// <summary>Confirms row group pruning and residual filtering preserve original positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PhysicalPositionsSurvivePruning()
    {
        const long target = 42;
        const long position = 3;
        IReadOnlyDictionary<string, object?>[] rows = [Row(0), Row(1), Row(0), Row(target)];
        await using var stream = new MemoryStream();
        var fields = new Dictionary<string, Type> { ["x"] = typeof(long) };
        const int groupRows = 2;
        var writer = new ParquetWriteOptions { RowGroupSize = groupRows };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), fields, stream, writer, CancellationToken.None);
        var groups = new List<bool>();
        var scan = new ParquetScanOptions { FileRowNumber = "pos", RowGroupVisited = (_, skip) => groups.Add(skip) };
        const string sql = "SELECT pos FROM read_parquet('input') WHERE x = 42";
        var found = await stream.QueryParquetAsync(sql, null, scan, CancellationToken.None).SingleAsync();
        await Assert.That(found["pos"]).IsEqualTo(position);
        await Assert.That(groups).IsEquivalentTo([true, false]);
    }

    /// <summary>Reads nested file rows and restarts numbering for every input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedFilesRestartPhysicalPositions()
    {
        using var root = new TransferRoot();
        ParquetField[] fields = [ParquetField.List(Items, ParquetField.Scalar("element", typeof(int)))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Items] = null },
            new Dictionary<string, object?> { [Items] = new object?[] { 1 } },
        ];
        foreach (var name in new[] { "a.parquet", "b.parquet" })
        {
            await using var output = File.Create(root.Combine(name));
            _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, new(), CancellationToken.None);
        }

        var options = new FileQueryOptions(1) { ParquetScan = new ParquetScanOptions { FileRowNumber = "pos" } };
        const string sql = "SELECT filename, pos FROM read_parquet(['a.parquet','b.parquet'], filename=true) WHERE items IS NOT NULL ORDER BY filename";
        var selected = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        const int fileCount = 2;
        await Assert.That(selected.Length).IsEqualTo(fileCount);
        await Assert.That(selected[0]["pos"]).IsEqualTo(1L);
        await Assert.That(selected[1]["pos"]).IsEqualTo(1L);
    }

    /// <summary>Rejects ambiguous and blank virtual names at binding.</summary>
    /// <param name="name">Requested virtual column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("X")]
    [Arguments(" ")]
    public async Task InvalidVirtualColumnNamesFailBinding(string name)
    {
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [Row(0)];
        var fields = new Dictionary<string, Type> { ["x"] = typeof(long) };
        await Parquet.WriteAsync(rows.ToAsyncEnumerable(), fields, stream, ParquetCompression.Uncompressed, CancellationToken.None);
        var scan = new ParquetScanOptions { FileRowNumber = name };
        const string sql = "SELECT * FROM read_parquet('input')";
        await Assert.That(async () => await stream.QueryParquetAsync(sql, null, scan, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Builds a one-column row.</summary>
    /// <param name="value">Physical column value.</param>
    /// <returns>The row.</returns>
    private static Dictionary<string, object?> Row(long value) => new() { ["x"] = value };
}
