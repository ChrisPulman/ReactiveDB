// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures one-row lag over interleaved partitions.</summary>
[MemoryDiagnoser]
public class WindowBenchmarks
{
    /// <summary>Number of interleaved partitions.</summary>
    private const int Partitions = 16;

    /// <summary>Generated input size.</summary>
    private const int Size = 10_000;

    /// <summary>Buffers all partition values before computing the lag checksum.</summary>
    /// <returns>Sum of preceding values.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> Buffered()
    {
        var groups = new List<int>[Partitions];
        await foreach (var row in Rows().ConfigureAwait(false))
        {
            (groups[row % Partitions] ??= []).Add(row);
        }

        long sum = 0;
        foreach (var group in groups)
        {
            for (var index = 1; index < group.Count; index++)
            {
                sum += group[index - 1];
            }
        }

        return sum;
    }

    /// <summary>Consumes lag results as they arrive.</summary>
    /// <returns>Sum of preceding values.</returns>
    [Benchmark]
    public async Task<long> Streaming()
    {
        long sum = 0;
        await foreach (var pair in Rows().Lag(static i => i % Partitions, static i => i).ConfigureAwait(false))
        {
            sum += pair.Value;
        }

        return sum;
    }

    /// <summary>Produces rows in window order.</summary>
    /// <returns>Interleaved input.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < Size; index++)
        {
            yield return index;
        }
    }
}
