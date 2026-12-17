// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures calendar age expressions.</summary>
[MemoryDiagnoser]
public class UnaryAgeBenchmarks
{
    /// <summary>Uses the captured UTC date implicitly.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Unary() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT age(DATE '2020-02-29') AS v FROM range(1024)",
        CancellationToken.None);

    /// <summary>Uses the captured UTC date explicitly.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Binary() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT age(today(),DATE '2020-02-29') AS v FROM range(1024)",
        CancellationToken.None);
}
