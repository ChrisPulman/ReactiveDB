// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares exact-statistics pruning with residual-only scanning.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Comparison operator = {Operation}")]
public class ParquetPruningBenchmarks
{
    /// <summary>Number of groups scanned.</summary>
    private const int Groups = 8;

    /// <summary>Readings per row group.</summary>
    private const int GroupSize = 1024;

    /// <summary>Fixture equality operand.</summary>
    private const int Wire42 = 42;

    /// <summary>Equality query shared by setup and measurements.</summary>
    private const string EqualityQuery = "SELECT x FROM read_parquet('input') WHERE x = 42";

    /// <summary>Encoded eight-group fixture prepared outside measurement.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the range or inequality token.</summary>
    [Params("<", "<=", ">", ">=", "!=", "<>")]
    public string Operation { get; set; } = ">";

    /// <summary>Builds the statistics fixture and verifies both scan decisions and results.</summary>
    /// <returns>Fixture verification completion.</returns>
    /// <exception cref="InvalidOperationException">Pruning decisions or results differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var fixture = new MemoryStream();
        var rows = new IReadOnlyDictionary<string, object?>[Groups * GroupSize];
        for (var x = 0; x < rows.Length; x++)
        {
            rows[x] = new Dictionary<string, object?> { ["x"] = x };
        }

        ParquetField[] fields = [ParquetField.Scalar("x", typeof(int))];
        var settings = new ParquetWriteOptions { RowGroupSize = GroupSize };
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, fixture, settings, CancellationToken.None);
        _encoded = fixture.ToArray();
        foreach (var enabled in new[] { false, true })
        {
            var visited = 0;
            var skipped = 0;
            void Visit(int index, bool skip)
            {
                if (index != visited)
                {
                    throw new InvalidOperationException("Unexpected group index.");
                }

                visited++;
                if (skip)
                {
                    skipped++;
                }
            }

            var options = new ParquetScanOptions { EnableRowGroupPruning = enabled, RowGroupVisited = Visit };
            await using var stream = new MemoryStream(_encoded, writable: false);
            var sum = 0;
            var count = 0;
            await foreach (var row in stream.QueryParquetAsync(EqualityQuery, null, options, CancellationToken.None))
            {
                sum += (int)row["x"]!;
                count++;
            }

            if (visited != Groups || skipped != (enabled ? Groups - 1 : 0) || count != 1 || sum != Wire42)
            {
                throw new InvalidOperationException("Unexpected Parquet row-group pruning result.");
            }
        }
    }

    /// <summary>Scans all groups.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Scan() => Execute(EqualityQuery, false);

    /// <summary>Skips the excluded group's page.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Prune() => Execute(EqualityQuery);

    /// <summary>Scans all groups for a range or inequality.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ComparisonScan() => Execute($"SELECT x FROM read_parquet('input') WHERE x {Operation} 42", false);

    /// <summary>Eliminates groups using comparison bounds.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ComparisonPrune() => Execute($"SELECT x FROM read_parquet('input') WHERE x {Operation} 42");

    /// <summary>Enumerates the query result.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="enabled">Whether row-group pruning is enabled.</param>
    /// <returns>Checksum.</returns>
    private async Task<int> Execute(string sql, bool enabled = true)
    {
        await using var stream = new MemoryStream(_encoded, writable: false);
        var sum = 0;
        await foreach (var row in stream.QueryParquetAsync(sql, null, new ParquetScanOptions { EnableRowGroupPruning = enabled }, CancellationToken.None))
        {
            sum += (int)row["x"]!;
        }

        return sum;
    }
}
