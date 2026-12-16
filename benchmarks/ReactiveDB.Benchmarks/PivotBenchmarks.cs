// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares pivots with four filtered sums over identical rows.</summary>
[MemoryDiagnoser]
public class PivotBenchmarks
{
    /// <summary>Source with 64 groups and four categories.</summary>
    private const string Input = "(SELECT i % 64 AS g, (i // 64) % 4 AS k, i AS n FROM range(4096) t(i)) d";

    /// <summary>Captured empty catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Evaluates four aggregate filters for each record.</summary>
    /// <returns>Number of wide rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Filtered() =>
        Snapshot.QuerySql(
            $"SELECT g, SUM(n) FILTER (WHERE k = 0) AS a, SUM(n) FILTER (WHERE k = 1) AS b, SUM(n) FILTER (WHERE k = 2) AS c, SUM(n) FILTER (WHERE k = 3) AS d FROM {Input} GROUP BY g",
            CancellationToken.None).CountAsync();

    /// <summary>Reads only the requested categories.</summary>
    /// <returns>Number of wide rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Explicit() =>
        Snapshot.QuerySql($"PIVOT {Input} ON k IN (0,1,2,3) USING SUM(n) GROUP BY g", CancellationToken.None).CountAsync();

    /// <summary>Discovers categories during reduction.</summary>
    /// <returns>Number of wide rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Discovered() =>
        Snapshot.QuerySql($"PIVOT {Input} ON k USING SUM(n) GROUP BY g", CancellationToken.None).CountAsync();
}
