// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures vector operator binding and evaluation.</summary>
[MemoryDiagnoser]
public class VectorOperatorBenchmarks
{
    /// <summary>Computes distances over a thousand rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Distance() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT [i,0] <-> [0,i] AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
