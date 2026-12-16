// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures equality probes against a reusable inner relation.</summary>
[MemoryDiagnoser]
public class CorrelationBenchmarks
{
    /// <summary>Catalog for integer series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Checks membership using an independent inner query.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Membership() =>
        Snapshot.QuerySql("SELECT i FROM range(500) a(i) WHERE i IN (SELECT j FROM range(250) b(j))", CancellationToken.None).CountAsync();

    /// <summary>Checks membership using a correlated predicate.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Existence() =>
        Snapshot.QuerySql("SELECT i FROM range(500) a(i) WHERE EXISTS (SELECT 1 FROM range(250) b(j) WHERE b.j = a.i)", CancellationToken.None).CountAsync();

    /// <summary>Probes the middle series before resolving the child expression.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> NestedSeek() =>
        Snapshot.QuerySql(
            "SELECT (SELECT (SELECT c.k FROM range(250) c(k) WHERE c.k = a.i) FROM range(250) b(j) WHERE b.j = a.i) AS item FROM range(500) a(i)",
            CancellationToken.None).CountAsync();

    /// <summary>Scans the middle series with an equivalent computed predicate.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> NestedScan() =>
        Snapshot.QuerySql(
            "SELECT (SELECT (SELECT c.k FROM range(250) c(k) WHERE c.k = a.i) FROM range(250) b(j) WHERE b.j + 0 = a.i) AS item FROM range(500) a(i)",
            CancellationToken.None).CountAsync();

    /// <summary>Returns the matching value or null for each probe.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Scalar() =>
        Snapshot.QuerySql("SELECT (SELECT b.j FROM range(250) b(j) WHERE b.j = a.i) AS item FROM range(500) a(i)", CancellationToken.None).CountAsync();
}
