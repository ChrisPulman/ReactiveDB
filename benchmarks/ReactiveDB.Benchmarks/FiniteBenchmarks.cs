// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures floating-point classification during projection.</summary>
[MemoryDiagnoser]
public class FiniteBenchmarks
{
    /// <summary>Classifies numeric values from a series.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Numeric() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT isfinite(i) AS f, isinf(i) AS n, isnan(i) AS x FROM range(1024) t(i)",
        CancellationToken.None);
}
