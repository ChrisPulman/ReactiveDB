// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures expression evaluation and materialization over 1,024 input rows.</summary>
[MemoryDiagnoser]
public class TextSplitBenchmarks
{
    /// <summary>Measures Split over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Split() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT string_split('a,b,c,d',',') AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures Field over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Field() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT split_part('a,b,c,d',',',3) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Measures SplitThenIndex over generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> SplitThenIndex() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT string_split('a,b,c,d',',')[3] AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
