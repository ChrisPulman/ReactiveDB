// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures compensated sum accumulation.</summary>
[MemoryDiagnoser]
public class PreciseTotalsBenchmarks
{
    /// <summary>Accumulates numeric metrics over a thousand rows.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Totals() => new Database().Current.QuerySql(
        "SELECT fsum(i) AS s, favg(i) AS a, geometric_mean(i) AS g FROM range(1,1025) r(i)",
        CancellationToken.None).SingleAsync();
}
