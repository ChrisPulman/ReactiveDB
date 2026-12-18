// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures clock binding and projection across a range.</summary>
[MemoryDiagnoser]
public class CurrentLocalClockBenchmarks
{
    /// <summary>Projects a fixed timestamp.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Literal() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT TIMESTAMP '2026-01-01 00:00:00' AS ts FROM range(1024)",
        CancellationToken.None);

    /// <summary>Projects a shared timestamp.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> LocalClock() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT current_localtimestamp() AS ts, current_localtime() AS tm FROM range(1024)",
        CancellationToken.None);
}
