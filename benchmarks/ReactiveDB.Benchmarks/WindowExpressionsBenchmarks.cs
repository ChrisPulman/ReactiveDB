// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures scalar expressions around window results.</summary>
[MemoryDiagnoser]
public class WindowExpressionsBenchmarks
{
    /// <summary>Shared read-only catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Indexes a list produced by a moving window.</summary>
    /// <returns>Number of result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> IndexedList() => Snapshot.QuerySql(
        "SELECT (list(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW))[1] AS f FROM (VALUES (1,10),(2,20)) t(i,v) ORDER BY i",
        CancellationToken.None).CountAsync();

    /// <summary>Combines a source value with a moving window sum.</summary>
    /// <returns>Number of result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Arithmetic() => Snapshot.QuerySql(
        "SELECT v + sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS adjusted FROM (VALUES (1,10),(2,20)) t(i,v) ORDER BY i",
        CancellationToken.None).CountAsync();

    /// <summary>Combines source columns, direct windows and computed windows.</summary>
    /// <returns>Number of result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Mixed() => Snapshot.QuerySql(
        "SELECT i, row_number() OVER (ORDER BY i) AS position, 2 * sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS doubled_total FROM (VALUES (1,10),(2,20)) t(i,v) ORDER BY i",
        CancellationToken.None).CountAsync();
}
