// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures paired aggregate calculations.</summary>
[MemoryDiagnoser]
public class WeightedAverageBenchmarks
{
    /// <summary>Calculates a weighted mean.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Weighted() =>
        new Database().Current.QuerySql("SELECT weighted_avg(i,i) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Calculates a weighted mean with local ordering.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Ordered() =>
        new Database().Current.QuerySql("SELECT weighted_avg(i,i ORDER BY i DESC) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Calculates a regression statistic.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Regression() =>
        new Database().Current.QuerySql("SELECT regr_slope(i,i) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
