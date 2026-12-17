// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list extrema materialization.</summary>
[MemoryDiagnoser]
public class ListExtremaReductionBenchmarks
{
    /// <summary>Materializes the ten largest values.</summary>
    /// <returns>Materialized query results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Largest() =>
        new Database().Current.QuerySql("SELECT list_aggregate(list(i), 'max', 10) FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync();
}
