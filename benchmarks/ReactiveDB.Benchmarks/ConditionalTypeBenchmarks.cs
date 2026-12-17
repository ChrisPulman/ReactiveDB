// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares implicit and explicit type promotion in conditional expressions.</summary>
[MemoryDiagnoser]
public class ConditionalTypeBenchmarks
{
    /// <summary>Shared snapshot for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Promotes the integer branch to BIGINT implicitly.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ImplicitPromotion() =>
        Snapshot.QuerySql(
            "SELECT IF(i % 2 = 0, 1, CAST(i AS BIGINT)) AS v FROM range(10000) t(i)",
            CancellationToken.None).CountAsync();

    /// <summary>Explicitly casts the integer branch to BIGINT.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ExplicitPromotion() =>
        Snapshot.QuerySql(
            "SELECT IF(i % 2 = 0, CAST(1 AS BIGINT), CAST(i AS BIGINT)) AS v FROM range(10000) t(i)",
            CancellationToken.None).CountAsync();
}
