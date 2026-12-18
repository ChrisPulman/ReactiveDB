// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures search path membership materialization.</summary>
[MemoryDiagnoser]
public class SearchPathFunctionBenchmarks
{
    /// <summary>Materializes the membership result for generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Membership() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT in_search_path('reactivedb', 'main') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
