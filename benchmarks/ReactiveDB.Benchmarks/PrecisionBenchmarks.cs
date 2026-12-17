// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures precision projections over integer and decimal inputs.</summary>
[MemoryDiagnoser]
public class PrecisionBenchmarks
{
    /// <summary>Rounds integer values to tens.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> IntegerPrecision() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ROUND(i,-1) AS r, TRUNC(i,-1) AS t FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Rounds fractional values with both midpoint policies.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DecimalPrecision() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ROUND(i * 0.125,2) AS r, ROUND_EVEN(i * 0.125,2) AS e FROM range(1024) r(i)",
        CancellationToken.None);
}
