// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures sampling over a generated series.</summary>
[MemoryDiagnoser]
public class SamplingBenchmarks
{
    /// <summary>Immutable query context shared by all benchmarks.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Counts all input rows.</summary>
    /// <returns>The number of rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> FullScan() =>
        Snapshot.QuerySql("SELECT i FROM range(100000) AS t(i)", CancellationToken.None).CountAsync();

    /// <summary>Samples ten rows using a reservoir.</summary>
    /// <returns>The number of sampled rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Reservoir() =>
        Snapshot.QuerySql("SELECT i FROM range(100000) AS t(i) USING SAMPLE 10 ROWS (reservoir, 42)", CancellationToken.None).CountAsync();

    /// <summary>Samples individual rows at ten percent.</summary>
    /// <returns>The number of sampled rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Bernoulli() =>
        Snapshot.QuerySql("SELECT i FROM range(100000) AS t(i) USING SAMPLE 10% (bernoulli, 42)", CancellationToken.None).CountAsync();

    /// <summary>Samples chunks at ten percent.</summary>
    /// <returns>The number of sampled rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SystemBlocks() =>
        Snapshot.QuerySql("SELECT i FROM range(100000) AS t(i) USING SAMPLE 10% (system, 42)", CancellationToken.None).CountAsync();
}
