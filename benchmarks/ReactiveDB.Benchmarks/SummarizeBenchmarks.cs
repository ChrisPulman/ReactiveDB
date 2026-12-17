// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a summary with its underlying aggregate bundle.</summary>
[MemoryDiagnoser]
public class SummarizeBenchmarks
{
    /// <summary>Reusable empty catalog for the generated range.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Computes the summary statistics for the generated column.</summary>
    /// <returns>Summary rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Summarize() =>
        Snapshot.QuerySql("SUMMARIZE SELECT i FROM range(100000) t(i)", CancellationToken.None).ToArrayAsync();

    /// <summary>Computes the same aggregate bundle directly.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Aggregates() =>
        Snapshot.QuerySql(
            "SELECT min(i) AS minimum, max(i) AS maximum, approx_count_distinct(i) AS distinct_count, avg(i) AS mean, "
            + "stddev(i) AS deviation, approx_quantile(i, [0.25, 0.5, 0.75]) AS quartiles, "
            + "count(*) AS total_count, count(i) AS non_null_count FROM range(100000) t(i)", CancellationToken.None).ToArrayAsync();
}
