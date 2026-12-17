// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures directional rounding and sign classification in SQL projections.</summary>
[MemoryDiagnoser]
public class DirectionalBenchmarks
{
    /// <summary>Rounds fractional double values in both directions.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DoubleRounding() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ceil(CAST(i AS DOUBLE) / 10.0) AS c, floor(CAST(i AS DOUBLE) / 10.0) AS f, even(CAST(i AS DOUBLE) / 10.0) AS e FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Classifies and rounds integer values.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> IntegerRoundingAndSign() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ceiling(i - 512) AS c, sign(i - 512) AS s, even(i - 512) AS e FROM range(1024) r(i)",
        CancellationToken.None);
}
