// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures expression evaluation and materialization over 1,024 input rows.</summary>
[MemoryDiagnoser]
public class ListAggregateBenchmarks
{
    /// <summary>Measures Sum over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Sum() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_sum([i,i,i,i]) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures NamedSum over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> NamedSum() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_aggregate([i,i,i,i], 'sum') AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures Variance over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Variance() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_var_pop([i,i,i,i]) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
