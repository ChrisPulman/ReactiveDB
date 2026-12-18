// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures equivalent dense ranking spellings.</summary>
[MemoryDiagnoser]
public class RankDenseAliasBenchmarks
{
    /// <summary>Catalog for generated input.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Measures the canonical spelling.</summary>
    /// <returns>The last ranked row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> DenseRank() =>
        Snapshot.QuerySql("SELECT DENSE_RANK() OVER (ORDER BY i / 10) AS position FROM range(10000) t(i)", CancellationToken.None).LastAsync();

    /// <summary>Measures the alias spelling.</summary>
    /// <returns>The last ranked row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> RankDense() =>
        Snapshot.QuerySql("SELECT RANK_DENSE() OVER (ORDER BY i / 10) AS position FROM range(10000) t(i)", CancellationToken.None).LastAsync();
}
