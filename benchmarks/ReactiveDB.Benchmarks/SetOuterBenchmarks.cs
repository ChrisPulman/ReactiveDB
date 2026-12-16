// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two equivalent correlated membership queries.</summary>
[MemoryDiagnoser]
public class SetOuterBenchmarks
{
    /// <summary>Shared snapshot for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Evaluates two scalar selections.</summary>
    /// <returns>Matching row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Union() =>
        Snapshot.QuerySql(
            "SELECT i FROM range(256) o(i) WHERE i IN (SELECT i + 1 UNION ALL SELECT i)",
            CancellationToken.None).CountAsync();

    /// <summary>Evaluates the same two candidates in a table value constructor.</summary>
    /// <returns>Matching row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Values() =>
        Snapshot.QuerySql(
            "SELECT i FROM range(256) o(i) WHERE i IN (VALUES (i + 1), (i))",
            CancellationToken.None).CountAsync();
}
