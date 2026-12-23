// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks signed statistics pruning across file globs.</summary>
public sealed class FileParquetGlobStatisticsTests
{
    /// <summary>The number of rows in each row group.</summary>
    private const int GroupSize = 2;

    /// <summary>The number of observed row groups.</summary>
    private const int GroupCount = 4;

    /// <summary>The whole-file size budget used by file query options.</summary>
    private const int FileBudget = 1_048_576;

    /// <summary>The name of the signed integer column.</summary>
    private const string Column = "v";

    /// <summary>Signed values in the first file.</summary>
    private static readonly int[] FirstValues = [-20, -10, 1, 4];

    /// <summary>Signed values in the second file.</summary>
    private static readonly int[] SecondValues = [-6, -5, 7, 9];

    /// <summary>Values retained by the SQL predicate in sorted order.</summary>
    private static readonly int[] Expected = [-6, -5, 1, 4];

    /// <summary>Prunes excluded groups per file while preserving residual SQL results.</summary>
    /// <param name="function">The Parquet table function alias.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("read_parquet")]
    [Arguments("parquet_scan")]
    public async Task SignedRangeAcrossFiles(string function)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await WriteAsync(Path.Combine(root.FullName, "a.parquet"), FirstValues);
            await WriteAsync(Path.Combine(root.FullName, "b.parquet"), SecondValues);
            var db = new Database { FileTransferRoot = root.FullName };
            var sql = $"SELECT v FROM {function}('*.parquet') WHERE v >= -6 AND v <= 4 ORDER BY v";
            var visits = new List<(int Index, bool Skipped)>();
            var controlVisits = new List<(int Index, bool Skipped)>();
            var selected = await QueryAsync(db, sql, true, visits);
            var control = await QueryAsync(db, sql, false, controlVisits);

            await Assert.That(selected.Length).IsEqualTo(Expected.Length);
            await Assert.That(control.Length).IsEqualTo(Expected.Length);
            for (var index = 0; index < Expected.Length; index++)
            {
                await Assert.That(selected[index][Column]).IsEqualTo(Expected[index]);
                await Assert.That(control[index][Column]).IsEqualTo(Expected[index]);
            }

            await Assert.That(visits.Count).IsEqualTo(GroupCount);
            await Assert.That(controlVisits.Count).IsEqualTo(GroupCount);
            for (var index = 0; index < GroupCount; index++)
            {
                await Assert.That(visits[index].Index).IsEqualTo(index % GroupSize);
                await Assert.That(controlVisits[index]).IsEqualTo((index % GroupSize, false));
            }

            await Assert.That(visits[0].Skipped).IsNotEqualTo(visits[1].Skipped);
            await Assert.That(visits[GroupSize].Skipped).IsNotEqualTo(visits[GroupSize + 1].Skipped);
            await Assert.That(visits[0].Skipped).IsNotEqualTo(visits[GroupSize].Skipped);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Runs the glob query with an observer and selected pruning policy.</summary>
    /// <param name="db">The database with a granted file root.</param>
    /// <param name="sql">The query.</param>
    /// <param name="pruning">Whether statistics pruning is enabled.</param>
    /// <param name="visits">The row-group observations.</param>
    /// <returns>The selected rows.</returns>
    private static async Task<Row[]> QueryAsync(Database db, string sql, bool pruning, List<(int Index, bool Skipped)> visits)
    {
        var scan = new ParquetScanOptions { EnableRowGroupPruning = pruning, RowGroupVisited = (index, skipped) => visits.Add((index, skipped)) };
        var options = new FileQueryOptions(FileBudget) { ParquetScan = scan };
        return await db.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Writes two groups of signed integers with exact statistics.</summary>
    /// <param name="path">The destination filename.</param>
    /// <param name="values">The values in group order.</param>
    /// <returns>The write task.</returns>
    private static async Task WriteAsync(string path, int[] values)
    {
        await using var stream = File.Create(path);
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Column] = values[index] };
        }

        var schema = new Dictionary<string, Type> { [Column] = typeof(int) };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, new ParquetWriteOptions { RowGroupSize = GroupSize }, CancellationToken.None);
    }
}
