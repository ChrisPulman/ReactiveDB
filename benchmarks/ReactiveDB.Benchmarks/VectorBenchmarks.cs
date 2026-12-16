// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures expression evaluation and materialization over 1,024 input rows.</summary>
[MemoryDiagnoser]
public class VectorBenchmarks
{
    /// <summary>Measures Distance over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Distance() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_distance([i,1,2],[3,4,5]) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures Dot over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Dot() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT array_inner_product([i,1,2],[3,4,5]) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures Cosine over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Cosine() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_cosine_similarity([i,1,2],[3,4,5]) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
