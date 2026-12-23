// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality Bloom pruning across Parquet file globs.</summary>
public sealed class FileParquetGlobBloomTests
{
    /// <summary>Rows in each group, and groups in each file.</summary>
    private const int GroupSize = 2;

    /// <summary>Rows in the two-file fixture.</summary>
    private const int FileRows = 4;

    /// <summary>Identifier of the matching row in the second file.</summary>
    private const int SecondMatch = 6;

    /// <summary>Magnitude of the bounds around the absent value.</summary>
    private const int Endpoint = 10;

    /// <summary>Filter allocation for the two-value groups.</summary>
    private const int BloomBytes = 1_024;

    /// <summary>Required file-query whole-file limit.</summary>
    private const int MaximumWholeFileBytes = 1_024 * 1_024;

    /// <summary>Prunes absent interior values only when a filter exists and Bloom pruning is enabled.</summary>
    /// <param name="function">Parquet table-function alias.</param>
    /// <param name="writeBloom">Whether the files contain Bloom filters.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_parquet", false)]
    [Arguments("read_parquet", true)]
    [Arguments("parquet_scan", false)]
    [Arguments("parquet_scan", true)]
    public async Task InteriorEqualityUsesBloomAcrossFiles(string function, bool writeBloom)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await WriteAsync(Path.Combine(root.FullName, "a.parquet"), 0, writeBloom);
            await WriteAsync(Path.Combine(root.FullName, "b.parquet"), FileRows, writeBloom);
            var database = new Database { FileTransferRoot = root.FullName };
            var sql = $"SELECT id, x FROM {function}('*.parquet') AS p WHERE x = 0 ORDER BY id";
            var visited = new List<(int Group, bool Skipped)>();
            var scan = new ParquetScanOptions { RowGroupVisited = (group, skipped) => visited.Add((group, skipped)) };
            var rows = await database.QueryFilesSqlAsync(sql, new(MaximumWholeFileBytes) { ParquetScan = scan }, CancellationToken.None).ToArrayAsync();
            await AssertRowsAsync(rows);
            await Assert.That(visited.Count).IsEqualTo(FileRows);
            await Assert.That(visited.Count(static item => item.Group == 0 && item.Skipped)).IsEqualTo(writeBloom ? GroupSize : 0);
            await Assert.That(visited.Count(static item => item.Group == 0 && !item.Skipped)).IsEqualTo(writeBloom ? 0 : GroupSize);
            await Assert.That(visited.Count(static item => item.Group == 1 && !item.Skipped)).IsEqualTo(GroupSize);

            visited.Clear();
            var noBloom = new ParquetScanOptions { EnableBloomFilterPruning = false, RowGroupVisited = (group, skipped) => visited.Add((group, skipped)) };
            var baseline = await database.QueryFilesSqlAsync(sql, new(MaximumWholeFileBytes) { ParquetScan = noBloom }, CancellationToken.None).ToArrayAsync();
            await AssertRowsAsync(baseline);
            await Assert.That(visited.Count).IsEqualTo(FileRows);
            await Assert.That(visited.Count(static item => item.Group == 0 && !item.Skipped)).IsEqualTo(GroupSize);
            await Assert.That(visited.Count(static item => item.Group == 1 && !item.Skipped)).IsEqualTo(GroupSize);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Writes two groups whose bounds both contain zero.</summary>
    /// <param name="path">Fixture path.</param>
    /// <param name="firstId">First row identifier.</param>
    /// <param name="writeBloom">Whether to write filters.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, int firstId, bool writeBloom)
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["id"] = firstId, ["x"] = -Endpoint },
            new Dictionary<string, object?> { ["id"] = firstId + 1, ["x"] = Endpoint },
            new Dictionary<string, object?> { ["id"] = firstId + GroupSize, ["x"] = 0 },
            new Dictionary<string, object?> { ["id"] = firstId + GroupSize + 1, ["x"] = Endpoint },
        ];
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int), ["x"] = typeof(int) };
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = writeBloom ? BloomBytes : 0 };
        await using var stream = File.Create(path);
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
        var filters = await Parquet.ReadBloomFiltersAsync(stream, ["x"], CancellationToken.None);
        await Assert.That(filters.Count).IsEqualTo(GroupSize);
        if (writeBloom)
        {
            await Assert.That(filters[0]).IsNotNull();
            await Assert.That(filters[1]).IsNotNull();
            await Assert.That(filters[0]!.MightContain(new byte[sizeof(int)])).IsFalse();
            await Assert.That(filters[1]!.MightContain(new byte[sizeof(int)])).IsTrue();
        }
        else
        {
            await Assert.That(filters[0]).IsNull();
            await Assert.That(filters[1]).IsNull();
        }
    }

    /// <summary>Checks both matching rows and their ordering.</summary>
    /// <param name="rows">Rows returned by SQL.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(GroupSize);
        await Assert.That(rows[0]["id"]).IsEqualTo(GroupSize);
        await Assert.That(rows[0]["x"]).IsEqualTo(0);
        await Assert.That(rows[1]["id"]).IsEqualTo(SecondMatch);
        await Assert.That(rows[1]["x"]).IsEqualTo(0);
    }
}
