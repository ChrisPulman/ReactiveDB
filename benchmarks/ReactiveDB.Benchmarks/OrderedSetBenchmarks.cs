// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ordered-set aggregates over generated values.</summary>
[MemoryDiagnoser]
public class OrderedSetBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Computes a continuous percentile.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Continuous() =>
        Snapshot.QuerySql("SELECT percentile_cont(0.75) WITHIN GROUP (ORDER BY i) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes several descending discrete percentiles.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> DiscreteList() =>
        Snapshot.QuerySql("SELECT percentile_disc([0.25,0.5,0.75]) WITHIN GROUP (ORDER BY i DESC) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes the ordered mode of repeated values.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Mode() =>
        Snapshot.QuerySql("SELECT mode() WITHIN GROUP (ORDER BY i % 100 DESC) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();
}
