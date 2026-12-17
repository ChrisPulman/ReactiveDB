// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares calendar field extraction forms.</summary>
[MemoryDiagnoser]
public class ExtractBenchmarks
{
    /// <summary>Reads a field through standard extraction syntax.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Extract() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT extract(year FROM DATE '2024-01-01') AS y FROM range(1024)",
        CancellationToken.None);

    /// <summary>Reads the same field through the scalar function.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DatePart() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT date_part('year', DATE '2024-01-01') AS y FROM range(1024)",
        CancellationToken.None);
}
