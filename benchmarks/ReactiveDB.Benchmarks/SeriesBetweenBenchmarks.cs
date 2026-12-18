// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL binding and a complete filtered scan without allocating per-output rows.</summary>
[MemoryDiagnoser]
public class SeriesBetweenBenchmarks
{
    /// <summary>Common query with partial final block and 50,001 matches; the computed argument keeps the aggregate on the row scan.</summary>
    private const string Query = "SELECT COUNT(i + 0) AS n FROM range(100003) t(i) WHERE ";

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

    /// <summary>Applies the typed bounded batch filter to the same input.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Batch() =>
        Snapshot.QuerySql(Query + Predicate, CancellationToken.None).SingleAsync();
}
