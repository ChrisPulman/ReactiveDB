// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures numeric grouping key handling.</summary>
[MemoryDiagnoser]
public class NumericKeysBenchmarks
{
    /// <summary>Groups ordinary numeric inputs.</summary>
    /// <returns>Group count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Ordinary() => new Database().Current.QuerySql(
        "SELECT i%16 AS k, COUNT(*) AS n FROM range(1024) r(i) GROUP BY ALL",
        CancellationToken.None).CountAsync();

    /// <summary>Groups values beyond decimal range.</summary>
    /// <returns>Group count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Large() => new Database().Current.QuerySql(
        "SELECT (i%16)*1e100 AS k, COUNT(*) AS n FROM range(1024) r(i) GROUP BY ALL",
        CancellationToken.None).CountAsync();
}
