// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares complete glob Parquet SQL execution with and without row-group pruning.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Glob Parquet selective scan")]
public class FileParquetPruningBenchmarks
{
    /// <summary>Number of homogeneous telemetry files.</summary>
    private const int FileCount = 4;

    /// <summary>Rows per file.</summary>
    private const int RowsPerFile = 4096;

    /// <summary>Rows per physical row group.</summary>
    private const int GroupRows = 256;

    /// <summary>Selective equality value present once in every file.</summary>
    private const int Target = 42;

    /// <summary>Whole-file byte limit, unused by streaming Parquet reads.</summary>
    private const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Common full SQL projection and predicate.</summary>
    private const string Query = "SELECT x FROM read_parquet('telemetry-*.parquet') WHERE x = 42";

    /// <summary>Isolated file fixture directory.</summary>
    private string _root = null!;

    /// <summary>Database granting access to fixture files.</summary>
    private Database _database = null!;

    /// <summary>Pruning-enabled options reused during measurements.</summary>
    private FileQueryOptions _enabled = null!;

    /// <summary>Pruning-disabled options reused during measurements.</summary>
    private FileQueryOptions _disabled = null!;

    /// <summary>Enumerates reusable ordered telemetry values for one file.</summary>
    /// <returns>Physical integer records.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowsPerFile; index++)
        {
            yield return new Dictionary<string, object?> { ["x"] = index };
        }
    }

    /// <summary>Writes files before measurement and verifies results and pruning decisions.</summary>
    /// <returns>Fixture preparation completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reactivedb-file-pruning-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_root);
        _database = new() { FileTransferRoot = _root };
        _enabled = new(MaximumBytes) { ParquetScan = new() { EnableRowGroupPruning = true } };
        _disabled = new(MaximumBytes) { ParquetScan = new() { EnableRowGroupPruning = false } };
        ParquetField[] fields = [ParquetField.Scalar("x", typeof(int))];
        for (var file = 0; file < FileCount; file++)
        {
            await using var stream = File.Create(Path.Combine(_root, $"telemetry-{file}.parquet"));
            _ = await Parquet.WriteFieldsAsync(Records(), fields, stream, new ParquetWriteOptions { RowGroupSize = GroupRows }, CancellationToken.None);
        }

        await VerifyAsync(true);
        await VerifyAsync(false);
    }

    /// <summary>Deletes the isolated file fixture.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    /// <summary>Materializes the full selective SQL query with pruning disabled.</summary>
    /// <returns>Matching telemetry records.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Unpruned() =>
        _database.QueryFilesSqlAsync(Query, _disabled, CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the identical glob query using physical row-group pruning.</summary>
    /// <returns>Matching telemetry records.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Pruned() =>
        _database.QueryFilesSqlAsync(Query, _enabled, CancellationToken.None).ToArrayAsync();

    /// <summary>Checks actual row-group decisions and residual query results.</summary>
    /// <param name="enabled">Whether pruning should eliminate excluded groups.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">Pruning decisions or query results differ.</exception>
    private async Task VerifyAsync(bool enabled)
    {
        var visits = new List<bool>();
        void Visit(int index, bool skip)
        {
            if (index != visits.Count % (RowsPerFile / GroupRows))
            {
                throw new InvalidOperationException("Unexpected per-file group index.");
            }

            visits.Add(skip);
        }

        var options = new FileQueryOptions(MaximumBytes) { ParquetScan = new() { EnableRowGroupPruning = enabled, RowGroupVisited = Visit } };
        var rows = await _database.QueryFilesSqlAsync(Query, options, CancellationToken.None).ToArrayAsync();
        const int groups = FileCount * (RowsPerFile / GroupRows);
        var skipped = 0;
        foreach (var skip in visits)
        {
            if (skip)
            {
                skipped++;
            }
        }

        if (rows.Length != FileCount || visits.Count != groups || skipped != (enabled ? groups - FileCount : 0))
        {
            throw new InvalidOperationException("Unexpected glob Parquet pruning decisions.");
        }

        foreach (var row in rows)
        {
            if (!Equals(row["x"], Target))
            {
                throw new InvalidOperationException("Unexpected glob Parquet predicate result.");
            }
        }
    }
}
