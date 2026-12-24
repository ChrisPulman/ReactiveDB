// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares integer equality scans with and without Bloom pruning.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Parquet Bloom equality scan")]
public class ParquetBloomScanBenchmarks
{
    /// <summary>Number of row groups in the generated file.</summary>
    private const int GroupCount = 8;

    /// <summary>Number of even-valued rows in each group.</summary>
    private const int GroupSize = 512;

    /// <summary>Spacing between generated integer values.</summary>
    private const int ValueStep = 2;

    /// <summary>Bloom filter bytes per column chunk.</summary>
    private const int BloomBytes = 8192;

    /// <summary>An absent odd value inside every group's minimum and maximum.</summary>
    private const string Query = "SELECT x FROM read_parquet('input') WHERE x = 511";

    /// <summary>Statistics-only scan options over the same encoded file.</summary>
    private static readonly ParquetScanOptions StatisticsOptions = new() { EnableBloomFilterPruning = false };

    /// <summary>Bloom-enabled scan options over the same encoded file.</summary>
    private static readonly ParquetScanOptions BloomOptions = new() { EnableBloomFilterPruning = true };

    /// <summary>Generated file retained outside the timed methods.</summary>
    private byte[] _encoded = [];

    /// <summary>Writes the fixture and checks scan results and row-group decisions.</summary>
    /// <returns>Fixture setup completion.</returns>
    /// <exception cref="InvalidOperationException">The generated fixture does not exercise the expected paths.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var rows = new IReadOnlyDictionary<string, object?>[GroupCount * GroupSize];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["x"] = (index % GroupSize) * ValueStep };
        }

        ParquetField[] fields = [ParquetField.Scalar("x", typeof(int))];
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = BloomBytes };
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, options, CancellationToken.None).ConfigureAwait(false);
        _encoded = output.ToArray();
        await VerifyAsync(false).ConfigureAwait(false);
        await VerifyAsync(true).ConfigureAwait(false);
    }

    /// <summary>Scans with statistics enabled and Bloom pruning disabled.</summary>
    /// <returns>The number of matching rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> StatisticsOnly() => ExecuteAsync(StatisticsOptions);

    /// <summary>Scans the same file with statistics and Bloom pruning enabled.</summary>
    /// <returns>The number of matching rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> BloomFilter() => ExecuteAsync(BloomOptions);

    /// <summary>Checks that the absent value requires scanning without Bloom and is pruned with it.</summary>
    /// <param name="bloom">Whether Bloom pruning is enabled.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">The scan results or row-group decisions are unexpected.</exception>
    private async Task VerifyAsync(bool bloom)
    {
        var visits = new List<(int Ordinal, bool Skipped)>();
        void Visit(int index, bool isSkipped) => visits.Add((index, isSkipped));

        var options = new ParquetScanOptions { EnableBloomFilterPruning = bloom, RowGroupVisited = Visit };
        var count = await ExecuteAsync(options).ConfigureAwait(false);
        if (count != 0 || visits.Count != GroupCount)
        {
            throw new InvalidOperationException("Unexpected equality scan result or pruning decision.");
        }

        for (var index = 0; index < visits.Count; index++)
        {
            if (visits[index] != (index, bloom))
            {
                throw new InvalidOperationException("Unexpected row-group visit.");
            }
        }
    }

    /// <summary>Enumerates the same equality query with the selected scan options.</summary>
    /// <param name="options">Row-group pruning controls.</param>
    /// <returns>The number of matching rows.</returns>
    private async Task<int> ExecuteAsync(ParquetScanOptions options)
    {
        await using var stream = new MemoryStream(_encoded, writable: false);
        var count = 0;
        await foreach (var row in stream.QueryParquetAsync(Query, null, options, CancellationToken.None).ConfigureAwait(false))
        {
            _ = row;
            count++;
        }

        return count;
    }
}
