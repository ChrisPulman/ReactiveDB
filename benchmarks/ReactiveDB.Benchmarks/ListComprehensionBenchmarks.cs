// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equivalent list comprehension and lambda expressions.</summary>
[MemoryDiagnoser]
public class ListComprehensionBenchmarks
{
    /// <summary>Stable list reused across invocations.</summary>
    private static readonly int[] Items = CreateItems();

    /// <summary>Single mapped list operand.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Filters even values and increments them using a comprehension.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Comprehension() =>
        Read("SELECT [x + 1 FOR x IN items IF x % 2 = 0] AS result FROM data");

    /// <summary>Filters even values and increments them using list functions.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> FilterAndTransform() =>
        Read("SELECT list_transform(list_filter(items, lambda x: x % 2 = 0), lambda x: x + 1) AS result FROM data");

    /// <summary>Creates the stable set of sequential inputs.</summary>
    /// <returns>Input values.</returns>
    private static int[] CreateItems()
    {
        const int size = 1024;
        var items = new int[size];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = i;
        }

        return items;
    }

    /// <summary>Projects one list per operation.</summary>
    /// <param name="sql">Expression under test.</param>
    /// <returns>Single row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Read(string sql) =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).SingleAsync();
}
