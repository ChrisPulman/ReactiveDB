// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures equivalent predicates over 16,384 candidate pairs.</summary>
[MemoryDiagnoser]
public class JoinOperandBenchmarks
{
    /// <summary>Reusable series catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Counts matching pairs for <c>b.j = (SELECT k FROM range(128) c(k) WHERE c.k = a.i)</c>.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> LeftScalar() =>
        Snapshot.QuerySql("SELECT a.i FROM range(128) a(i) JOIN range(128) b(j) ON b.j = (SELECT k FROM range(128) c(k) WHERE c.k = a.i)", CancellationToken.None).CountAsync();

    /// <summary>Counts matching pairs for <c>b.j IN (SELECT k FROM range(128) c(k) WHERE c.k = a.i)</c>.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> LeftMembership() =>
        Snapshot.QuerySql("SELECT a.i FROM range(128) a(i) JOIN range(128) b(j) ON b.j IN (SELECT k FROM range(128) c(k) WHERE c.k = a.i)", CancellationToken.None).CountAsync();

    /// <summary>Counts matching pairs for <c>EXISTS (SELECT 1 FROM range(1) c(k) WHERE a.i = b.j)</c>.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> BothSides() =>
        Snapshot.QuerySql("SELECT a.i FROM range(128) a(i) JOIN range(128) b(j) ON EXISTS (SELECT 1 FROM range(1) c(k) WHERE a.i = b.j)", CancellationToken.None).CountAsync();

    /// <summary>Counts matching pairs for <c>a.i + 0 = b.j</c>.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Direct() =>
        Snapshot.QuerySql("SELECT a.i FROM range(128) a(i) JOIN range(128) b(j) ON a.i + 0 = b.j", CancellationToken.None).CountAsync();
}
