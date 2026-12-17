// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares approximate and exact distinct counts over 200,000 rows.</summary>
[MemoryDiagnoser]
public class ApproxDistinctBenchmarks
{
    /// <summary>Counts distinct values exactly.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Exact() =>
        new Database().Current.QuerySql("SELECT count(DISTINCT i % 100000) FROM range(200000) t(i)", CancellationToken.None).ToArrayAsync();

    /// <summary>Estimates the number of distinct values.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Approximate() =>
        new Database().Current.QuerySql("SELECT approx_count_distinct(i % 100000) FROM range(200000) t(i)", CancellationToken.None).ToArrayAsync();
}
