// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares approximate and exact top ten values over a skewed series.</summary>
[MemoryDiagnoser]
public class ApproxTopKBenchmarks
{
    /// <summary>Skewed source common to both queries.</summary>
    private const string Source = " FROM (SELECT CASE WHEN i % 10 < 8 THEN i % 10 ELSE i END AS v FROM range(200000) t(i)) s";

    /// <summary>Counts and orders all distinct values exactly.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Exact() =>
        new Database().Current.QuerySql($"SELECT v, count(*) AS n{Source} GROUP BY v ORDER BY n DESC LIMIT 10", CancellationToken.None).ToArrayAsync();

    /// <summary>Estimates the ten most frequent values.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Approximate() =>
        new Database().Current.QuerySql($"SELECT approx_top_k(v, 10){Source}", CancellationToken.None).ToArrayAsync();
}
