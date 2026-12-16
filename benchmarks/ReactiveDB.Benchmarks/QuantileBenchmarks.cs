// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact quantile reductions over generated values.</summary>
[MemoryDiagnoser]
public class QuantileBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Computes one continuous quantile.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Continuous() =>
        Snapshot.QuerySql("SELECT quantile_cont(i, 0.75) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes the same quantile after evaluating a row predicate.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Scanned() =>
        Snapshot.QuerySql("SELECT quantile_cont(i, 0.75) AS value FROM range(10000) t(i) WHERE i >= 0", CancellationToken.None).SingleAsync();

    /// <summary>Computes several discrete quantiles in one reduction.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> DiscreteList() =>
        Snapshot.QuerySql("SELECT quantile_disc(i, [0.25,0.5,0.75]) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes a quantile from a list.</summary>
    /// <returns>Scalar result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> List() =>
        Snapshot.QuerySql("SELECT list_quantile_cont(range(10000), 0.75) AS value", CancellationToken.None).SingleAsync();
}
