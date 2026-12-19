// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures continuous statistical reductions over timestamp instants.</summary>
[MemoryDiagnoser]
public class InstantStatisticsBenchmarks
{
    /// <summary>Computes median, quartiles and absolute deviation over a thousand instants.</summary>
    /// <returns>Materialized statistical results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Instants() => new Database().Current.QuerySql(
        "SELECT median(v), quantile_cont(v,[0.25,0.5,0.75]), mad(v) FROM "
        + "(SELECT to_timestamp(i) AS v FROM range(1024) t(i)) s",
        CancellationToken.None).SingleAsync();
}
