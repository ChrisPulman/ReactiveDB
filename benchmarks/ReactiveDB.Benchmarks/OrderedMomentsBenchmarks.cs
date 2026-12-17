// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ordered and unordered higher moments.</summary>
[MemoryDiagnoser]
public class OrderedMomentsBenchmarks
{
    /// <summary>Calculates unordered skewness.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Unordered() =>
        new Database().Current.QuerySql("SELECT skewness(i) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Calculates skewness in descending order.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Ordered() =>
        new Database().Current.QuerySql("SELECT skewness(i ORDER BY i DESC) AS v FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
