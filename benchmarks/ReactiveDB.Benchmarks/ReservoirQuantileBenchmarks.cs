// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares sampled and exact discrete quantiles over generated values.</summary>
[MemoryDiagnoser]
public class ReservoirQuantileBenchmarks
{
    /// <summary>Shared read-only catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Calculates the exact median over the generated values.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Exact() =>
        Snapshot.QuerySql("SELECT quantile_disc(i % 100003, 0.5) AS value FROM range(200000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Estimates the median using a bounded reservoir.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Reservoir() =>
        Snapshot.QuerySql("SELECT reservoir_quantile(i % 100003, 0.5) AS value FROM range(200000) t(i)", CancellationToken.None).SingleAsync();
}
