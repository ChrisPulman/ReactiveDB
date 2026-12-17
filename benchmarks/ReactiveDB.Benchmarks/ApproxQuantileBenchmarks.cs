// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares exact sorting and centroid compression on a permuted numeric sequence.</summary>
[MemoryDiagnoser]
public class ApproxQuantileBenchmarks
{
    /// <summary>Visits each integer from zero through 199999 once.</summary>
    private const string Source = " FROM (SELECT (i * 7919) % 200000 AS v FROM range(200000) t(i)) s";

    /// <summary>Sorts observations once for three probabilities.</summary>
    /// <returns>Median and upper tail estimates.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Exact() =>
        new Database().Current.QuerySql($"SELECT quantile_cont(v,[0.5,0.95,0.99]){Source}", CancellationToken.None).ToArrayAsync();

    /// <summary>Compresses observations once for three probabilities.</summary>
    /// <returns>Median and upper tail estimates.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Approximate() =>
        new Database().Current.QuerySql($"SELECT approx_quantile(v,[0.5,0.95,0.99]){Source}", CancellationToken.None).ToArrayAsync();
}
