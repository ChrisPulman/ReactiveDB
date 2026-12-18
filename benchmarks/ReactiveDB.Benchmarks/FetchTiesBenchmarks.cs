// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized FETCH pagination with and without boundary peers.</summary>
[MemoryDiagnoser]
public class FetchTiesBenchmarks
{
    /// <summary>Reads a page including its boundary peers.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> WithTies() =>
        new Database().Current.QuerySql("SELECT i,i%16 AS k FROM range(4096) t(i) ORDER BY k OFFSET 10 ROWS FETCH FIRST 10 ROWS WITH TIES", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Reads a fixed page from the same ordering.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Only() =>
        new Database().Current.QuerySql("SELECT i,i%16 AS k FROM range(4096) t(i) ORDER BY k OFFSET 10 ROWS FETCH FIRST 10 ROWS ONLY", CancellationToken.None).ToArrayAsync().AsTask();
}
