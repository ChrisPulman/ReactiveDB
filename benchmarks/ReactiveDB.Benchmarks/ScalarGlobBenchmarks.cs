// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized scalar wildcard matching.</summary>
[MemoryDiagnoser]
public class ScalarGlobBenchmarks
{
    /// <summary>Materializes wildcard match results.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Match() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ('best.txt' GLOB '[a-z]*.txt') AS matched FROM range(1024)",
        CancellationToken.None);
}
