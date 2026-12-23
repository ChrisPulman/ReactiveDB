// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks rooted multi-file Parquet Bloom pruning in the Native AOT consumer.</summary>
internal static class FileParquetPruningChecks
{
    /// <summary>Column used by the writer and predicate.</summary>
    private const string Column = "x";

    /// <summary>Requested value inside both files' statistics bounds.</summary>
    private const int Target = 42;

    /// <summary>Upper bound shared by both files.</summary>
    private const int Maximum = 1000;

    /// <summary>Number of bytes in each Bloom filter.</summary>
    private const int FilterBytes = 1024;

    /// <summary>Number of rows per file.</summary>
    private const int GroupRows = 2;

    /// <summary>Checks globbed file scans, Bloom decisions and residual results.</summary>
    /// <returns>Smoke verification completion.</returns>
    /// <exception cref="InvalidOperationException">A scan decision or output row is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-file-parquet-");
        var token = CancellationToken.None;
        try
        {
            await WriteAsync(Path.Combine(directory.FullName, "absent.parquet"), 1, token).ConfigureAwait(false);
            await WriteAsync(Path.Combine(directory.FullName, "present.parquet"), Target, token).ConfigureAwait(false);
            var database = new Database { FileTransferRoot = directory.FullName };
            var visited = new List<(int Index, bool Skipped)>();
            var options = new FileQueryOptions(0)
            {
                ParquetScan = new ParquetScanOptions
                {
                    RowGroupVisited = (index, skipped) => visited.Add((index, skipped)),
                },
            };
            const string sql = "SELECT x FROM read_parquet('*.parquet') WHERE x = 42";
            var rows = await database.QueryFilesSqlAsync(sql, options, token).ToArrayAsync(token).ConfigureAwait(false);
            if (rows is not [var row] || row[Column] is not Target
                || visited.Count != GroupRows
                || visited.Count(static item => item.Index == 0 && item.Skipped) != 1
                || visited.Count(static item => item.Index == 0 && !item.Skipped) != 1)
            {
                throw new InvalidOperationException("Multi-file Parquet Bloom pruning smoke failed.");
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Writes a single Bloom-indexed group spanning the requested value.</summary>
    /// <param name="path">Temporary output path.</param>
    /// <param name="first">First row value.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, int first, CancellationToken token)
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [new Dictionary<string, object?> { [Column] = first }, new Dictionary<string, object?> { [Column] = Maximum }];
        ParquetField[] fields = [ParquetField.Scalar(Column, typeof(int))];
        var options = new ParquetWriteOptions { RowGroupSize = GroupRows, BloomFilterBytes = FilterBytes };
        await using var output = File.Create(path);
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, options, token)
            .ConfigureAwait(false);
    }
}
