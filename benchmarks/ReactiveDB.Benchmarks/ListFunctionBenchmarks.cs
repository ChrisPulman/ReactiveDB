// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures sorting a materialized list.</summary>
[MemoryDiagnoser]
public class ListFunctionBenchmarks
{
    /// <summary>Sort over ten thousand values.</summary>
    private const string Query = "SELECT list_sort(list(i)) FROM range(10000) AS t(i)";

    /// <summary>Empty catalog shared by both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Sorts the aggregate list.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Sort() => Snapshot.QuerySql(Query, CancellationToken.None).SingleAsync();
}
