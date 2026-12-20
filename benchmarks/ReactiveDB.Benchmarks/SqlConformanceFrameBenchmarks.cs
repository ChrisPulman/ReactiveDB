// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures representative preceding and following SQL frame witnesses.</summary>
[MemoryDiagnoser]
public class SqlConformanceFrameBenchmarks
{
    /// <summary>Snapshot used by both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Measures a moving preceding sum.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Preceding() => Snapshot.QuerySql(
        "SELECT sum(i) OVER (ORDER BY i ROWS 1 PRECEDING) AS v FROM range(1000) t(i)",
        CancellationToken.None).CountAsync();

    /// <summary>Measures a following frame including empty trailing frames.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Following() => Snapshot.QuerySql(
        "SELECT count(*) OVER (ORDER BY i ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING) AS v FROM range(1000) t(i)",
        CancellationToken.None).CountAsync();
}
