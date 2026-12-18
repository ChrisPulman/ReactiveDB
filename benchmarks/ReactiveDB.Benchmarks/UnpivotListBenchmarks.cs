// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized common type list construction.</summary>
[MemoryDiagnoser]
public class UnpivotListBenchmarks
{
    /// <summary>Constructs and materializes lists with mixed numeric inputs.</summary>
    /// <returns>Materialized query rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Construct() => new Database().Current
        .QuerySql("SELECT unpivot_list(i, i::DOUBLE, NULL) AS value FROM range(1000) t(i)", CancellationToken.None)
        .ToArrayAsync().AsTask();
}
