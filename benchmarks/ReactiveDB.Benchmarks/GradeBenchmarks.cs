// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures positional list sorting.</summary>
[MemoryDiagnoser]
public class GradeBenchmarks
{
    /// <summary>Typed input columns.</summary>
    private static readonly Dictionary<string, Func<int[], object?>> Columns = new() { ["v"] = static row => row };

    /// <summary>Typed vector input.</summary>
    private static readonly int[][] Rows = [new int[1024]];

    /// <summary>Grades a typed vector.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Typed() =>
        Rows.ToAsyncEnumerable().QuerySql("SELECT list_grade_up(v) AS g FROM inputs", Columns).SingleAsync();

    /// <summary>Sorts positions for small lists over a thousand rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Grade() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT list_grade_up([i,0,1]) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
