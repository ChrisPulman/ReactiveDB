// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures floating-point stepping and sign classification in projections.</summary>
[MemoryDiagnoser]
public class NextAfterBenchmarks
{
    /// <summary>Steps double values toward a target.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DoubleSteps() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT nextafter(i, 2048) AS n FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Steps float values and classifies their signs.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> FloatStepsAndSigns() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT nextafter(CAST(i AS FLOAT), CAST(2048 AS FLOAT)) AS n, signbit(CAST(i AS FLOAT)) AS s FROM range(1024) r(i)",
        CancellationToken.None);
}
