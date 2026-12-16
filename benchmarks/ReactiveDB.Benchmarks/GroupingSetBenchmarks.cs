// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares subtotal plans for identical two-level input keys.</summary>
[MemoryDiagnoser]
public class GroupingSetBenchmarks
{
    /// <summary>Computed keys used in every branch.</summary>
    private const string Input = "FROM (SELECT i % 8 AS a, i % 31 AS b, i AS v FROM range(4096) t(i)) d";

    /// <summary>Series catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Scans each level separately.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Separate() =>
        Snapshot.QuerySql(
            $"SELECT a, b, SUM(v) AS s {Input} GROUP BY a,b UNION ALL SELECT a, NULL, SUM(v) {Input} GROUP BY a UNION ALL SELECT NULL AS a, NULL AS b, SUM(v) {Input}",
            CancellationToken.None).CountAsync();

    /// <summary>Scans a single time.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Rollup() =>
        Snapshot.QuerySql($"SELECT a, b, SUM(v) AS s {Input} GROUP BY ROLLUP(a,b)", CancellationToken.None).CountAsync();

    /// <summary>Scans explicit alternatives.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Sets() =>
        Snapshot.QuerySql($"SELECT a, b, SUM(v) AS s {Input} GROUP BY GROUPING SETS ((a,b),(a),())", CancellationToken.None).CountAsync();
}
