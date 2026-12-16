// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares separate and shared non-null indexes for equivalent value expressions.</summary>
[MemoryDiagnoser]
public class NonNullBenchmarks
{
    /// <summary>Every tenth value is present.</summary>
    private const string Source = " FROM (SELECT i, CASE WHEN i % 10 = 0 THEN i END AS v FROM range(10000) t(i)) s WINDOW w AS (ORDER BY i)";

    /// <summary>Catalog for generated rows.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Uses two differently spelled inputs to build independent indexes.</summary>
    /// <returns>Final pair.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Separate() =>
        Snapshot.QuerySql($"SELECT LAG(v IGNORE NULLS) OVER w AS a, LEAD(V IGNORE NULLS) OVER w AS b{Source}", CancellationToken.None).LastAsync();

    /// <summary>Uses one non-null index for both directions.</summary>
    /// <returns>Final pair.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Shared() =>
        Snapshot.QuerySql($"SELECT LAG(v IGNORE NULLS) OVER w AS a, LEAD(v IGNORE NULLS) OVER w AS b{Source}", CancellationToken.None).LastAsync();
}
