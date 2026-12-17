// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures interval conversion and inferred table insertion.</summary>
[MemoryDiagnoser]
public class IntervalStorageBenchmarks
{
    /// <summary>Inserts interval scalars.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Scalar() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT CAST('1 month 2 days 3 microseconds' AS INTERVAL) AS span FROM range(1024)",
        CancellationToken.None);

    /// <summary>Inserts nested interval lists.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Nested() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT [[CAST('1 month' AS INTERVAL),NULL]] AS spans FROM range(1024)",
        CancellationToken.None);
}
