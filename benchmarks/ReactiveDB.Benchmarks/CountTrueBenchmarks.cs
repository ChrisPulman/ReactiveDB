// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures conditional count materialization.</summary>
[MemoryDiagnoser]
public class CountTrueBenchmarks
{
    /// <summary>Counts predicates across a generated input.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> CountTrue() => new Database().ExecuteSqlAsync(
        "CREATE TABLE result AS SELECT countif(i % 2 = 0) AS n FROM range(1024) t(i)",
        CancellationToken.None);
}
