// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares indexed membership with quantified comparisons.</summary>
[MemoryDiagnoser]
public class SubqueryBenchmarks
{
    /// <summary>Catalog for generated subquery inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Evaluates IN on two integer series.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Membership() =>
        Snapshot.QuerySql("SELECT i FROM range(500) t(i) WHERE i IN (SELECT j FROM range(250) u(j))", CancellationToken.None).CountAsync();

    /// <summary>Evaluates = ANY on two integer series.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Equality() =>
        Snapshot.QuerySql("SELECT i FROM range(500) t(i) WHERE i = ANY (SELECT j FROM range(250) u(j))", CancellationToken.None).CountAsync();

    /// <summary>Evaluates &gt; ALL on two integer series.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Ordered() =>
        Snapshot.QuerySql("SELECT i FROM range(500) t(i) WHERE i > ALL (SELECT j FROM range(250) u(j))", CancellationToken.None).CountAsync();
}
