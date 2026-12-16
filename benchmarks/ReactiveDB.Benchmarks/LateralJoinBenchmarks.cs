// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures correlated probes and demand-driven pair enumeration.</summary>
[MemoryDiagnoser]
public class LateralJoinBenchmarks
{
    /// <summary>Reusable catalog for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Counts qualified matches.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Qualified() =>
        Snapshot.QuerySql("SELECT a.i, b.j FROM range(500) a(i) CROSS JOIN LATERAL (SELECT j FROM range(500) c(j) WHERE c.j = a.i) b", CancellationToken.None).CountAsync();

    /// <summary>Counts bare name matches.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Unqualified() =>
        Snapshot.QuerySql("SELECT a.i, b.j FROM range(500) a(i) CROSS JOIN LATERAL (SELECT j FROM range(500) c(j) WHERE j = i) b", CancellationToken.None).CountAsync();

    /// <summary>Counts the first sixteen pairs of a smaller input.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SmallPage() =>
        Snapshot.QuerySql("SELECT a.i, b.j FROM range(500) a(i) CROSS JOIN LATERAL (SELECT j + a.i AS j FROM range(500) c(j)) b LIMIT 16", CancellationToken.None).CountAsync();

    /// <summary>Counts the first sixteen pairs of a larger input.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> LargePage() =>
        Snapshot.QuerySql("SELECT a.i, b.j FROM range(500) a(i) CROSS JOIN LATERAL (SELECT j + a.i AS j FROM range(500000) c(j)) b LIMIT 16", CancellationToken.None).CountAsync();
}
