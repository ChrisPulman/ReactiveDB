// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL list resizing.</summary>
[MemoryDiagnoser]
public class ListResizeBenchmarks
{
    /// <summary>Input element count.</summary>
    private const int InputCount = 1024;

    /// <summary>Input values reused by each query.</summary>
    private static readonly int[] Items = CreateItems();

    /// <summary>Maps the input to a SQL column.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Grows a list with a non-null fill value.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Grow() =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql("SELECT list_resize(items, 2048, 7) AS value FROM data", Columns, CancellationToken.None).SingleAsync();

    /// <summary>Shrinks a list.</summary>
    /// <returns>Projected result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Shrink() =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql("SELECT array_resize(items, 512) AS value FROM data", Columns, CancellationToken.None).SingleAsync();

    /// <summary>Creates the input outside the measured path.</summary>
    /// <returns>Input integers.</returns>
    private static int[] CreateItems()
    {
        var items = new int[InputCount];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = i;
        }

        return items;
    }
}
