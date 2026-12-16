// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures small membership and larger list set operations.</summary>
[MemoryDiagnoser]
public class ListSetBenchmarks
{
    /// <summary>Input prepared outside measured calls.</summary>
    private static readonly int[] Items = CreateItems();

    /// <summary>Mapped input list.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Scans a small list for its last element.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> SmallMembership() => Read("SELECT list_has([1,2,3],3) AS result FROM data");

    /// <summary>Finds a shared value in a larger input.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Any() => Read("SELECT list_has_any(items,[512,1023]) AS result FROM data");

    /// <summary>Checks every requested value.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> All() => Read("SELECT list_has_all(items,[0,512,1023]) AS result FROM data");

    /// <summary>Copies a small intersection.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Intersect() => Read("SELECT list_intersect(items,[0,512,1023]) AS result FROM data");

    /// <summary>Builds a sequential input.</summary>
    /// <returns>Values.</returns>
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

    /// <summary>Reads one projected result.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> Read(string sql) =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).SingleAsync();
}
