// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares bounded aggregate output sorting with full output sorting.</summary>
[System.Diagnostics.DebuggerDisplay("Groups = {Groups}")]
[MemoryDiagnoser]
public class GroupedTopNBenchmarks
{
    /// <summary>Gets or sets the number of independent aggregate groups.</summary>
    [Params(4096, 65_536)]
    public int Groups { get; set; }

    /// <summary>Sorts every completed group.</summary>
    /// <returns>Materialized ordered outputs.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Full() =>
        new Database().Current.QuerySql($"SELECT i, COUNT(*) AS n FROM range({Groups}) t(i) GROUP BY i ORDER BY n DESC, i DESC", CancellationToken.None).ToArrayAsync();

    /// <summary>Retains and sorts only the requested prefix.</summary>
    /// <returns>Materialized ordered page.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Bounded() =>
        new Database().Current.QuerySql($"SELECT i, COUNT(*) AS n FROM range({Groups}) t(i) GROUP BY i ORDER BY n DESC, i DESC LIMIT 10 OFFSET 5", CancellationToken.None).ToArrayAsync();
}
