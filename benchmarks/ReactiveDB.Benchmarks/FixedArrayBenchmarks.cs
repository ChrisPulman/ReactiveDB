// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares fixed and variable length casts over the same numeric input.</summary>
[MemoryDiagnoser]
public class FixedArrayBenchmarks
{
    /// <summary>Shared three-coordinate input.</summary>
    private static readonly int[] Point = [1, 0, 1];

    /// <summary>Maps a stable point without allocating a new array per row.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["v"] = static _ => Point };

    /// <summary>Converts variable-length lists.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Variable() => Read("SELECT CAST(v AS BIGINT[]) AS point FROM data");

    /// <summary>Converts and validates three-element arrays.</summary>
    /// <returns>Number of projections.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Fixed() => Read("SELECT CAST(v AS BIGINT[3]) AS point FROM data");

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
