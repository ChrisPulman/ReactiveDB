// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL key joins and general predicates on non-null integer inputs.</summary>
[MemoryDiagnoser]
public class JoinBenchmarks
{
    /// <summary>Catalog for two generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Indexes keys with null-safe equality.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> NullSafe() =>
        Snapshot.QuerySql("SELECT a.id FROM range(500) a(id) JOIN range(500) b(id) ON a.id IS NOT DISTINCT FROM b.id", CancellationToken.None).CountAsync();

    /// <summary>Indexes right keys for an equivalent non-null equality.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Equality() =>
        Snapshot.QuerySql("SELECT a.id FROM range(500) a(id) JOIN range(500) b(id) ON a.id = b.id", CancellationToken.None).CountAsync();

    /// <summary>Indexes one shared key.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SharedKey() =>
        Snapshot.QuerySql("SELECT id FROM range(500) a(id) JOIN range(500) b(id) USING (id)", CancellationToken.None).CountAsync();
}
