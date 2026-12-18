// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ungrouped reductions of a range-filtered series with the scalar row scan.</summary>
[MemoryDiagnoser]
public class SeriesReductionBenchmarks
{
    /// <summary>Common query with a partial final block and 50,001 matches.</summary>
    private const string Query = "SELECT COUNT(*) AS n, SUM(i) AS s FROM range(100003) t(i) WHERE ";

    /// <summary>Inclusive filter shared by both executions.</summary>
    private const string Predicate = "i BETWEEN 25001 AND 75001";

    /// <summary>Empty catalog shared by both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Parenthesizes the predicate to select the general scalar path.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Scalar() =>
        Snapshot.QuerySql($"{Query}({Predicate})", CancellationToken.None).SingleAsync();

    /// <summary>Reduces the clamped progression from its endpoints.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Clamped() =>
        Snapshot.QuerySql(Query + Predicate, CancellationToken.None).SingleAsync();
}
