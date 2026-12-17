// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares temporal field aliases with canonical names.</summary>
[MemoryDiagnoser]
public class DateAliasBenchmarks
{
    /// <summary>Uses abbreviated temporal units.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Alias() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT date_part('usecs',TIMESTAMP '2024-01-01 12:30:45.123456') AS v FROM range(1024)",
        CancellationToken.None);

    /// <summary>Uses canonical temporal units.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Canonical() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT date_part('microsecond',TIMESTAMP '2024-01-01 12:30:45.123456') AS v FROM range(1024)",
        CancellationToken.None);
}
