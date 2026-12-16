// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares three-way joins with an explicit intermediate projection.</summary>
[MemoryDiagnoser]
public class JoinChainBenchmarks
{
    /// <summary>Catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Projects the first pair into a derived table.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Derived() =>
        Snapshot.QuerySql("SELECT id FROM (SELECT id FROM range(1000) a(id) JOIN range(1000) b(id) USING (id)) ab JOIN range(1000) c(id) USING (id)", CancellationToken.None).CountAsync();

    /// <summary>Joins all three sources in one query block.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Chained() =>
        Snapshot.QuerySql("SELECT id FROM range(1000) a(id) JOIN range(1000) b(id) USING (id) JOIN range(1000) c(id) USING (id)", CancellationToken.None).CountAsync();
}
