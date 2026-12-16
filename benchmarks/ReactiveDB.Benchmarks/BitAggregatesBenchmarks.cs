// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bitwise reductions.</summary>
[MemoryDiagnoser]
public class BitAggregatesBenchmarks
{
    /// <summary>Reduces a series of integers.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Grouped() =>
        new Database().Current.QuerySql("SELECT bit_or(i) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Reduces a materialized integer list.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> List() =>
        new Database().Current.QuerySql("SELECT list_bit_xor(range(1000)) AS v", CancellationToken.None).ToArrayAsync().AsTask();
}
