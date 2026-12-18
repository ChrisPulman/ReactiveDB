// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures alternate aggregate names over numeric inputs.</summary>
[MemoryDiagnoser]
public class AggregateAliasBenchmarks
{
    /// <summary>Materializes all three aggregate results.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Aliases() => new Database().Current.QuerySql(
        "SELECT kahan_sum(i) AS s, variance_pop(i) AS p, var_sample(i) AS v FROM range(1,1025) r(i)",
        CancellationToken.None).SingleAsync();
}
