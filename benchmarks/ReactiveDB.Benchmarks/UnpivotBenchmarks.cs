// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two ways to turn paired measurements into named rows.</summary>
[MemoryDiagnoser]
public class UnpivotBenchmarks
{
    /// <summary>Two measurements per record.</summary>
    private const string Input = "(SELECT i AS id, i + 1 AS low, i + 2 AS high FROM range(4096) t(i)) d";

    /// <summary>Captured empty catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads the input once per column.</summary>
    /// <returns>Number of measurements.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> UnionAll() =>
        Snapshot.QuerySql($"SELECT id, 'low' AS metric, low AS n FROM {Input} UNION ALL SELECT id, 'high', high FROM {Input}", CancellationToken.None).CountAsync();

    /// <summary>Streams all measurements from one scan.</summary>
    /// <returns>Number of measurements.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Unpivot() =>
        Snapshot.QuerySql($"UNPIVOT {Input} ON low, high INTO NAME metric VALUE n", CancellationToken.None).CountAsync();
}
