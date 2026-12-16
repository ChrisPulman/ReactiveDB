// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equivalent window queries with separate and shared ordering.</summary>
[MemoryDiagnoser]
public class SqlWindowBenchmarks
{
    /// <summary>Catalog for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Uses two equivalent orderings on the non-null series.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Separate() =>
        Snapshot.QuerySql("SELECT RANK() OVER (ORDER BY i DESC) AS r, LAG(i) OVER (ORDER BY i DESC NULLS FIRST) AS v FROM range(10000) t(i)", CancellationToken.None).CountAsync();

    /// <summary>Reuses one cached key array and permutation.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Shared() =>
        Snapshot.QuerySql("SELECT RANK() OVER (ORDER BY i DESC) AS r, LAG(i) OVER (ORDER BY i DESC) AS v FROM range(10000) t(i)", CancellationToken.None).CountAsync();
}
