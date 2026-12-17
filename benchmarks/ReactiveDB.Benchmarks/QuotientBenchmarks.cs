// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures quotient and remainder projections.</summary>
[MemoryDiagnoser]
public class QuotientBenchmarks
{
    /// <summary>Projects integer and floor division aliases.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Quotients() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT divide(i,7) AS q, mod(i,7) AS r, fdiv(i,7) AS f, fmod(i,7) AS m FROM range(1024) r(i)",
        CancellationToken.None);
}
