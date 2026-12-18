// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded typed ingestion.</summary>
[MemoryDiagnoser]
public class TableIngestionBenchmarks
{
    /// <summary>Number of source rows.</summary>
    private const int RowCount = 1024;

    /// <summary>Maximum chunk size.</summary>
    private const int ChunkSize = 128;

    /// <summary>Materializes all chunks.</summary>
    /// <returns>Committed row count.</returns>
    [Benchmark]
    public async Task<long> Ingest()
    {
        var table = new Table<int, int>(static x => x);
        long total = 0;
        await foreach (var progress in table.IngestAsync(Rows(), ChunkSize, static x => x, CancellationToken.None))
        {
            total = progress.Total;
        }

        return total;
    }

    /// <summary>Produces typed input.</summary>
    /// <returns>Unique keys.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        for (var value = 0; value < RowCount; value++)
        {
            yield return value;
        }
    }
}
