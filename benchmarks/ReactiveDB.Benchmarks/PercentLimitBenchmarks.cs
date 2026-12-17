// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures cardinality buffering against ordinary streaming pagination.</summary>
[MemoryDiagnoser]
public class PercentLimitBenchmarks
{
    /// <summary>Reads a percentage page.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Percentage() =>
        new Database().Current.QuerySql("SELECT i FROM range(4096) t(i) LIMIT 25% OFFSET 10", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Reads the equivalent fixed page.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Integer() =>
        new Database().Current.QuerySql("SELECT i FROM range(4096) t(i) LIMIT 1024 OFFSET 10", CancellationToken.None).ToArrayAsync().AsTask();
}
