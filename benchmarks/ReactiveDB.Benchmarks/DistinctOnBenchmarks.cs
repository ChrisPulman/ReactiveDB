// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Finds the greatest value in each of 32 partitions.</summary>
[MemoryDiagnoser]
public class DistinctOnBenchmarks
{
    /// <summary>Identical source for each plan.</summary>
    private const string Input = "FROM (SELECT i % 32 AS g, i AS v FROM range(4096) t(i)) d";

    /// <summary>Series catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Ranks every row and filters to one per partition.</summary>
    /// <returns>Number of winners.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Ranked() =>
        Snapshot.QuerySql(
            $"SELECT g, v FROM (SELECT g, v, ROW_NUMBER() OVER (PARTITION BY g ORDER BY v DESC) AS rn {Input} QUALIFY rn = 1) q ORDER BY v DESC",
            CancellationToken.None).CountAsync();

    /// <summary>Retains only one row per key while scanning.</summary>
    /// <returns>Number of winners.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> DistinctOn() =>
        Snapshot.QuerySql($"SELECT DISTINCT ON (g) g, v {Input} ORDER BY v DESC", CancellationToken.None).CountAsync();
}
