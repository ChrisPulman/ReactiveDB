// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures hash join cancellation polling with and without matching rows.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Matches = {Matches}")]
public class JoinPollingBenchmarks
{
    /// <summary>Number of keys on each side.</summary>
    private const int RowCount = 1024;

    /// <summary>Gets or sets a value indicating whether all keys match.</summary>
    [Params(false, true)]
    public bool Matches { get; set; }

    /// <summary>Builds the index and probes the entire input.</summary>
    /// <returns>The sum of all matching pairs.</returns>
    [Benchmark]
    public async Task<int> Probe()
    {
        using var source = new CancellationTokenSource();
        var left = Enumerable.Range(0, RowCount).ToAsyncEnumerable();
        var right = Enumerable.Range(Matches ? 0 : RowCount, RowCount).ToAsyncEnumerable();
        var rows = left.InnerHashJoin(right, static key => key, static key => key, static (x, y) => x + y, null, source.Token);
        var sum = 0;
        await foreach (var row in rows)
        {
            sum += row;
        }

        return sum;
    }
}
