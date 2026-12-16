// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive generation with and without a set of visited rows.</summary>
[MemoryDiagnoser]
public class RecursionBenchmarks
{
    /// <summary>Catalog for the recursive query.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Generates an acyclic sequence without a distinct set.</summary>
    /// <returns>Generated count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> All() =>
        Snapshot.QuerySql("WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 AS n FROM t WHERE n < 1000) SELECT n FROM t", CancellationToken.None).CountAsync();

    /// <summary>Tracks all previously emitted keys.</summary>
    /// <returns>Generated count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Distinct() =>
        Snapshot.QuerySql("WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n + 1 AS n FROM t WHERE n < 1000) SELECT n FROM t", CancellationToken.None).CountAsync();
}
