// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares full row evaluation and endpoint-based series aggregation.</summary>
[MemoryDiagnoser]
public class SeriesBenchmarks
{
    /// <summary>Global aggregates over ten thousand values.</summary>
    private const string Query = "SELECT COUNT(*), SUM(i), MIN(i), MAX(i), AVG(i) FROM range(10000) AS t(i)";

    /// <summary>Empty catalog shared by both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Forces a scan with a predicate true for all generated integers.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Scan() => Snapshot.QuerySql($"{Query} WHERE i IS NOT NULL", CancellationToken.None).SingleAsync();

    /// <summary>Evaluates the same expressions from the progression bounds.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Endpoints() => Snapshot.QuerySql(Query, CancellationToken.None).SingleAsync();
}
