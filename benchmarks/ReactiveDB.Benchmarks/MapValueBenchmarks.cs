// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares first and last map lookups over the same numeric input.</summary>
[MemoryDiagnoser]
public class MapValueBenchmarks
{
    /// <summary>Number of keys.</summary>
    private const int Size = 64;

    /// <summary>Reused keys and values.</summary>
    private static readonly object[] Entries = Create();

    /// <summary>Maps each input row to the same preboxed entries.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["v"] = static _ => Entries };

    /// <summary>Selects the first entry.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> First() => Read("SELECT map(v,v)[0] AS result FROM data");

    /// <summary>Selects the last entry.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Last() => Read("SELECT map(v,v)[63] AS result FROM data");

    /// <summary>Preboxes keys outside the measured query.</summary>
    /// <returns>Unique keys.</returns>
    private static object[] Create()
    {
        var entries = new object[Size];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = i;
        }

        return entries;
    }

    /// <summary>Evaluates all projections.</summary>
    /// <param name="sql">Projection.</param>
    /// <returns>Number of projected rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<int> Read(string sql)
    {
        const int count = 1024;
        return Enumerable.Range(0, count).ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).CountAsync();
    }
}
