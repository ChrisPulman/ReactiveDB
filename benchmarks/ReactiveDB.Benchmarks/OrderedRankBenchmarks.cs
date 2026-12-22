// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares plain ranking with argument ordering over running and bounded frames.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Ordered rank over 4096 rows")]
public class OrderedRankBenchmarks
{
    /// <summary>Number of generated rows per operation.</summary>
    private const int RowCount = 4096;

    /// <summary>Maximum preceding distance of the bounded frame.</summary>
    private const int PrecedingRows = 31;

    /// <summary>Catalog for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Deterministic reverse-valued input in ascending physical order.</summary>
    private static readonly string Source = $" FROM (SELECT i, {RowCount} - i AS v FROM range({RowCount}) t(i)) input";

    /// <summary>Materializes ordinary ranking over the full partition.</summary>
    /// <returns>All ranked rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> PlainRank() =>
        Snapshot.QuerySql($"SELECT rank() OVER (ORDER BY v) AS r{Source}", CancellationToken.None).ToArrayAsync();

    /// <summary>Ranks the current value among all preceding rows using argument ordering.</summary>
    /// <returns>All running-frame ranks.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> RunningRows() =>
        Snapshot.QuerySql($"SELECT rank(ORDER BY v) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS r{Source}", CancellationToken.None).ToArrayAsync();

    /// <summary>Ranks the current value within a bounded physical frame.</summary>
    /// <returns>All bounded-frame ranks.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> BoundedRows() =>
        Snapshot.QuerySql($"SELECT rank(ORDER BY v) OVER (ORDER BY i ROWS BETWEEN {PrecedingRows} PRECEDING AND CURRENT ROW) AS r{Source}", CancellationToken.None).ToArrayAsync();
}
