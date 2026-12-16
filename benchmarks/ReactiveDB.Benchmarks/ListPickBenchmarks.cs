// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures positional selection and Boolean masking.</summary>
[MemoryDiagnoser]
public class ListPickBenchmarks
{
    /// <summary>Mask reused outside the measured path.</summary>
    private static readonly bool[] Mask = CreateMask();

    /// <summary>Mapped mask.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["mask"] = static _ => Mask };

    /// <summary>Selects a thousand positions in reverse order.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Select() =>
        new Database().Current.QuerySql("SELECT list_select(range(1000),range(1000,0,-1)) AS value", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Masks a thousand values with a repeated predicate.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Where() =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql(
            "SELECT list_where(range(1000),mask) AS value FROM data",
            Columns,
            CancellationToken.None).SingleAsync();

    /// <summary>Builds alternating mask values.</summary>
    /// <returns>Mask.</returns>
    private static bool[] CreateMask()
    {
        const int size = 1000;
        var result = new bool[size];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (i & 1) == 0;
        }

        return result;
    }
}
