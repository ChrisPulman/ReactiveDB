// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two equivalent ISO timestamp projections.</summary>
[MemoryDiagnoser]
public class DateFormatBenchmarks
{
    /// <summary>Renders separate fields.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Fields() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT strftime(now(), '%Y-%m-%d %H:%M:%S') AS ts FROM range(1024)",
        CancellationToken.None);

    /// <summary>Renders the equivalent combined pattern.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Combined() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT strftime(now(), '%c') AS ts FROM range(1024)",
        CancellationToken.None);
}
