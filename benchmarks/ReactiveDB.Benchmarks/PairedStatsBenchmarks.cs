// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures paired statistical reductions over generated rows.</summary>
[MemoryDiagnoser]
public class PairedStatsBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Computes a covariance and correlation.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Covariance() =>
        Snapshot.QuerySql("SELECT covar_pop(i * 2, i) AS covariance, corr(i * 2, i) AS correlation FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes regression coefficients.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Regression() =>
        Snapshot.QuerySql("SELECT regr_slope(i * 2, i) AS slope, regr_intercept(i * 2, i) AS intercept, regr_r2(i * 2, i) AS r2 FROM range(10000) t(i)", CancellationToken.None).SingleAsync();
}
