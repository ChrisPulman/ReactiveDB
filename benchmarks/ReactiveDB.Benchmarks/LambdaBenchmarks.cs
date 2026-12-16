// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list expressions over four elements per row.</summary>
[MemoryDiagnoser]
public class LambdaBenchmarks
{
    /// <summary>Transform four values per row.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Transform() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_transform([i,i,i,i], lambda x: x+1) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Filter four values per row.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Filter() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_filter([i,0,i,0], lambda x: x>0) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Reduce four values per row.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Reduce() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_reduce([i,i,i,i], lambda a,x: a+x) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
