// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct and field-based Julian day projections.</summary>
[MemoryDiagnoser]
public class JulianEpochBenchmarks
{
    /// <summary>Uses the direct Julian function.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Direct() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT julian(TIMESTAMP '2000-01-01 12:00:00') AS n FROM range(1024)",
        CancellationToken.None);

    /// <summary>Uses the shared field evaluator.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Extract() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT extract(jd FROM TIMESTAMP '2000-01-01 12:00:00') AS n FROM range(1024)",
        CancellationToken.None);
}
