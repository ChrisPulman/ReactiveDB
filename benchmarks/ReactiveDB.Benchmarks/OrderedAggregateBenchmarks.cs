// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a sorted subquery and aggregate-local ordering for one endpoint.</summary>
[MemoryDiagnoser]
public class OrderedAggregateBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads the first row after sorting the entire input.</summary>
    /// <returns>Single aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> SortInput() =>
        Snapshot.QuerySql("SELECT FIRST(i) AS highest FROM (SELECT i FROM range(10000) t(i) ORDER BY i DESC) ordered_rows", CancellationToken.None).SingleAsync();

    /// <summary>Retains the leading candidate during the input scan.</summary>
    /// <returns>Single aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> OrderedFirst() =>
        Snapshot.QuerySql("SELECT FIRST(i ORDER BY i + 0 DESC) AS highest FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Uses the progression bounds when the value and order key are identical.</summary>
    /// <returns>Single aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> SeriesEndpoint() =>
        Snapshot.QuerySql("SELECT FIRST(i ORDER BY i DESC) AS highest FROM range(10000) t(i)", CancellationToken.None).SingleAsync();
}
