// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures dispersion reductions over generated values.</summary>
[MemoryDiagnoser]
public class DispersionBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Calculates statistics directly over a generated range.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Range() =>
        Snapshot.QuerySql("SELECT var_pop(i) AS pop, stddev_samp(i) AS sample FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Scans the same range with a predicate.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Scan() =>
        Snapshot.QuerySql("SELECT var_pop(i) AS pop, stddev_samp(i) AS sample FROM range(10000) t(i) WHERE i IS NOT NULL", CancellationToken.None).SingleAsync();

    /// <summary>Calculates list reductions over the same generated inputs.</summary>
    /// <returns>Scalar results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Lists() =>
        Snapshot.QuerySql("SELECT list_var_pop(range(10000)) AS pop, list_stddev_samp(range(10000)) AS sample", CancellationToken.None).SingleAsync();
}
