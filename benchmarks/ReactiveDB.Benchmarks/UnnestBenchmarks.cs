// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list expansion across identical asynchronous input rows.</summary>
[MemoryDiagnoser]
public class UnnestBenchmarks
{
    /// <summary>Number of source lists.</summary>
    private const int Rows = 4096;

    /// <summary>Input values shared across iterations.</summary>
    private static readonly int[] Items = [1, 2, 3, 4];

    /// <summary>Mapped list reader.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int[], object?>> Columns = new Dictionary<string, Func<int[], object?>> { ["items"] = static row => row };

    /// <summary>Expands a mapped array with SQL.</summary>
    /// <returns>Number of output rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Mapped() => Enumerable.Repeat(Items, Rows).ToAsyncEnumerable().QuerySql("SELECT unnest(items) AS n FROM data", Columns, CancellationToken.None).CountAsync();

    /// <summary>Expands the same elements after constructing a SQL list per row.</summary>
    /// <returns>Number of output rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Literal() => Enumerable.Repeat(Items, Rows).ToAsyncEnumerable().QuerySql("SELECT unnest([1,2,3,4]) AS n FROM data", Columns, CancellationToken.None).CountAsync();

    /// <summary>Returns typed list elements and positions.</summary>
    /// <returns>Number of output rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Typed() => Enumerable.Repeat(Items, Rows).ToAsyncEnumerable().Unnest(static row => row, CancellationToken.None).CountAsync();
}
