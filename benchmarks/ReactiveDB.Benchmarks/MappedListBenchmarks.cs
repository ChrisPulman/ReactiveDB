// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures grouping mapped arrays by their contents.</summary>
[MemoryDiagnoser]
public class MappedListBenchmarks
{
    /// <summary>Reusable rows with repeated keys.</summary>
    private static readonly int[][] Items = CreateItems();

    /// <summary>Groups equal arrays created independently.</summary>
    /// <returns>Distinct row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Distinct() => Items.ToAsyncEnumerable()
        .QuerySql("SELECT DISTINCT v FROM inputs", new Dictionary<string, Func<int[], object?>> { ["v"] = static row => row }).CountAsync();

    /// <summary>Creates independent lists outside the measured query.</summary>
    /// <returns>Repeated keys.</returns>
    private static int[][] CreateItems()
    {
        const int count = 1024;
        const int distinct = 16;
        var items = new int[count][];
        for (var i = 0; i < count; i++)
        {
            items[i] = [i % distinct];
        }

        return items;
    }
}
