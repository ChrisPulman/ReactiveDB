// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures higher central moment aggregates.</summary>
[MemoryDiagnoser]
public class MomentsBenchmarks
{
    /// <summary>Computes sample skewness over a series.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Skewness() =>
        new Database().Current.QuerySql("SELECT skewness(i) AS v FROM range(10000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Computes population excess kurtosis over a series.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Kurtosis() =>
        new Database().Current.QuerySql("SELECT kurtosis_pop(i) AS v FROM range(10000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
