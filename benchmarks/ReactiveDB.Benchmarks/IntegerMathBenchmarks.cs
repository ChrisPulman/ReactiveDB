// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures integer arithmetic SQL functions.</summary>
[MemoryDiagnoser]
public class IntegerMathBenchmarks
{
    /// <summary>Computes postfix factorial in projections.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Factorials() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT CAST((i % 10)! AS BIGINT) AS f FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Computes divisors over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Divisors() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT gcd(i,24) AS g, lcm(i,24) AS l FROM range(1024) r(i)",
        CancellationToken.None);
}
