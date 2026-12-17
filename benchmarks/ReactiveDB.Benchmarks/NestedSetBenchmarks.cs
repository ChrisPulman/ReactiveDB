// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares list promotion in set operations over generated rows.</summary>
[MemoryDiagnoser]
public class NestedSetBenchmarks
{
    /// <summary>Shared snapshot for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Promotes the integer list input to a bigint list implicitly.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ImplicitPromotion() =>
        Snapshot.QuerySql(
            "SELECT [CAST(i AS INTEGER)] AS n FROM range(1000) t(i) UNION ALL SELECT [CAST(i AS BIGINT)] AS n FROM range(1000) t(i)",
            CancellationToken.None).CountAsync();

    /// <summary>Explicitly promotes the integer list input to a bigint list.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ExplicitPromotion() =>
        Snapshot.QuerySql(
            "SELECT CAST([CAST(i AS INTEGER)] AS BIGINT[]) AS n FROM range(1000) t(i) UNION ALL SELECT [CAST(i AS BIGINT)] AS n FROM range(1000) t(i)",
            CancellationToken.None).CountAsync();
}
