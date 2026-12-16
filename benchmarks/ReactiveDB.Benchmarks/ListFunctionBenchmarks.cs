// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares list operations on a shared sequence of unique integers.</summary>
[MemoryDiagnoser]
public class ListFunctionBenchmarks
{
    /// <summary>Input length.</summary>
    private const int Size = 1024;

    /// <summary>Stable list reused across invocations.</summary>
    private static readonly int[] Items = CreateItems();

    /// <summary>Single mapped list operand.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Copies and sorts the list in descending order.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Sort() => Read("SELECT list_reverse_sort(items) AS result FROM data");

    /// <summary>Counts unique elements without returning a list.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Unique() => Read("SELECT list_unique(items) AS result FROM data");

    /// <summary>Materializes a list of unique elements.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Distinct() => Read("SELECT list_distinct(items) AS result FROM data");

    /// <summary>Creates sequential values outside the measured path.</summary>
    /// <returns>Shared benchmark input.</returns>
    private static int[] CreateItems()
    {
        var items = new int[Size];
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
