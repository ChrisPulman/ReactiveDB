// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Finds the final value of 256 independent counters over sixteen generations.</summary>
[MemoryDiagnoser]
public class KeyedRecursionBenchmarks
{
    /// <summary>Common seed and recursive step.</summary>
    private const string Body = "(SELECT i AS id, 1 AS v FROM range(256) s(i) UNION ALL SELECT id, v + 1 AS v FROM t WHERE v < 16)";

    /// <summary>Stable query context.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Groups all candidates and returns their maximum per key.</summary>
    /// <returns>Final rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Grouped() =>
        Snapshot.QuerySql($"WITH RECURSIVE t AS {Body} SELECT id, MAX(v) AS v FROM t GROUP BY id", CancellationToken.None).ToArrayAsync();

    /// <summary>Replaces earlier rows in generation order.</summary>
    /// <returns>Final rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Last() =>
        Snapshot.QuerySql($"WITH RECURSIVE t USING KEY (id) AS {Body} TABLE t", CancellationToken.None).ToArrayAsync();

    /// <summary>Maintains the running maximum for each key.</summary>
    /// <returns>Final rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Maximum() =>
        Snapshot.QuerySql($"WITH RECURSIVE t USING KEY (id, max(v)) AS {Body} TABLE t", CancellationToken.None).ToArrayAsync();
}
