// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized sort keys for runtime generated rows.</summary>
[MemoryDiagnoser]
public class SortKeyBenchmarks
{
    /// <summary>Materializes binary keys with mixed directions.</summary>
    /// <returns>Number of inserted key rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Materialize() => new Database().ExecuteSqlAsync(
        "CREATE TABLE keys AS SELECT create_sort_key(i,'ASC NULLS LAST', CAST(i AS VARCHAR),'DESC NULLS FIRST') AS k FROM range(1024) t(i)",
        CancellationToken.None);
}
