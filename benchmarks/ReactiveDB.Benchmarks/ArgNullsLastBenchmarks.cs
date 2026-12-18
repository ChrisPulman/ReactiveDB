// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures value-associated extrema.</summary>
[MemoryDiagnoser]
public class ArgNullsLastBenchmarks
{
    /// <summary>Selects one associated value.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Scalar() =>
        new Database().Current.QuerySql("SELECT arg_max_nulls_last(i,i) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Selects ten associated values.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Top() =>
        new Database().Current.QuerySql("SELECT arg_max_nulls_last(i,i,10) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
