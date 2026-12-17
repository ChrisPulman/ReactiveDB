// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures histogram reductions over generated values.</summary>
[MemoryDiagnoser]
public class HistogramBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Counts each distinct computed value.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> DistinctValues() =>
        Snapshot.QuerySql("SELECT histogram(i % 100) AS value FROM range(100000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Counts values in bounded buckets.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Boundaries() =>
        Snapshot.QuerySql("SELECT histogram(i, [9999,19999,49999,99999]) AS value FROM range(100000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Counts specified values and the remaining values.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> ExactValues() =>
        Snapshot.QuerySql("SELECT histogram_exact(i % 100, [0,10,20,30]) AS value FROM range(100000) t(i)", CancellationToken.None).SingleAsync();
}
