// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks safe multi-file Parquet pruning with differing numeric schemas.</summary>
public sealed class FileParquetWideningTests
{
    /// <summary>Shared numeric column.</summary>
    private const string Column = "x";

    /// <summary>Value excluded by the SQL predicate.</summary>
    private const int Other = 99;

    /// <summary>Number of returned matching records.</summary>
    private const int MatchingRows = 2;

    /// <summary>Bloom filter size used by each column chunk.</summary>
    private const int BloomBytes = 32;

    /// <summary>Whole-file option limit, unused by Parquet scans.</summary>
    private const int WholeFileLimit = 1024;

    /// <summary>All row groups should be read when schemas require widening.</summary>
    private const string AllGroups = "0:R,1:R,0:R,1:R";

    /// <summary>Differing numeric physical types disable pruning for both files.</summary>
    /// <param name="function">Parquet table function alias.</param>
    /// <param name="floating">Whether the second file uses DOUBLE instead of BIGINT.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_parquet", false)]
    [Arguments("read_parquet", true)]
    [Arguments("parquet_scan", false)]
    [Arguments("parquet_scan", true)]
    public async Task WidenedFilesReadEveryGroup(string function, bool floating)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("a.parquet"), typeof(int), 1, Other);
        await WriteAsync(root.Combine("b.parquet"), floating ? typeof(double) : typeof(long), floating ? (object)1D : 1L, floating ? (object)(double)Other : (long)Other);
        var visited = new List<string>();
        void Observe(int index, bool skipped) => visited.Add($"{index}:{(skipped ? 'S' : 'R')}");
        var enabled = new FileQueryOptions(WholeFileLimit)
        {
            ParquetScan = new ParquetScanOptions { RowGroupVisited = Observe },
        };
        var sql = $"SELECT x FROM {function}('*.parquet') WHERE x = 1 ORDER BY x";
        var rows = await root.Database.QueryFilesSqlAsync(sql, enabled, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(MatchingRows);
        var expected = floating ? (object)1D : 1L;
        await Assert.That(rows[0][Column]).IsEqualTo(expected);
        await Assert.That(rows[1][Column]).IsEqualTo(expected);
        await Assert.That(string.Join(",", visited)).IsEqualTo(AllGroups);

        visited.Clear();
        var disabled = new FileQueryOptions(WholeFileLimit)
        {
            ParquetScan = new ParquetScanOptions { EnableRowGroupPruning = false, RowGroupVisited = Observe },
        };
        var reference = await root.Database.QueryFilesSqlAsync(sql, disabled, CancellationToken.None).ToArrayAsync();
        await Assert.That(reference.Length).IsEqualTo(MatchingRows);
        await Assert.That(reference[0][Column]).IsEqualTo(expected);
        await Assert.That(reference[1][Column]).IsEqualTo(expected);
        await Assert.That(string.Join(",", visited)).IsEqualTo(AllGroups);
    }

    /// <summary>Writes two single-row groups with statistics and Bloom filters.</summary>
    /// <param name="path">Output file path.</param>
    /// <param name="type">Physical column CLR type.</param>
    /// <param name="first">Matching value.</param>
    /// <param name="second">Nonmatching value.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, Type type, object first, object second)
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Column] = first },
            new Dictionary<string, object?> { [Column] = second },
        ];
        var schema = new Dictionary<string, Type> { [Column] = type };
        await using var stream = File.Create(path);
        var options = new ParquetWriteOptions { RowGroupSize = 1, BloomFilterBytes = BloomBytes };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
    }
}
