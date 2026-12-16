// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL flatten over nested lists.</summary>
[MemoryDiagnoser]
public class FlattenBenchmarks
{
    /// <summary>Number of inner lists.</summary>
    private const int ListCount = 64;

    /// <summary>Number of integers per inner list.</summary>
    private const int ElementCount = 16;

    /// <summary>Nested integer lists reused across invocations.</summary>
    private static readonly int[][] Items = CreateItems();

    /// <summary>Maps the benchmark input to a SQL column.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Flattens 64 lists containing 16 integers each.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Flatten() =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql("SELECT flatten(items) AS result FROM data", Columns, CancellationToken.None).SingleAsync();

    /// <summary>Creates the nested lists outside the measured path.</summary>
    /// <returns>Shared benchmark input.</returns>
    private static int[][] CreateItems()
    {
        var items = new int[ListCount][];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new int[ElementCount];
            for (var j = 0; j < items[i].Length; j++)
            {
                items[i][j] = (i * ElementCount) + j;
            }
        }

        return items;
    }
}
