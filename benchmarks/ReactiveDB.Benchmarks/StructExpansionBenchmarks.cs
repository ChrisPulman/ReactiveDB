// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct and expanded struct projections over the same numeric input.</summary>
[MemoryDiagnoser]
public class StructExpansionBenchmarks
{
    /// <summary>Maps each input row to its coordinate.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["v"] = static value => value };

    /// <summary>Selects fields directly.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Direct() => Read("SELECT v AS x, 0 AS y, 1 AS z FROM data");

    /// <summary>Expands struct fields.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Expanded() => Read("SELECT unnest(struct_pack(x := v, y := 0, z := 1)) FROM data");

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
