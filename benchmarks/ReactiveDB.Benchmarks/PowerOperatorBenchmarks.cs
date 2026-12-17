// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures infix exponentiation.</summary>
[MemoryDiagnoser]
public class PowerOperatorBenchmarks
{
    /// <summary>Squares each input using the caret operator.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Caret() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT i ^ 2 AS f FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Squares each input using the double-star operator.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DoubleStar() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT i ** 2 AS p FROM range(1024) r(i)",
        CancellationToken.None);
}
