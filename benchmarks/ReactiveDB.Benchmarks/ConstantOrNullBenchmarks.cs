// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of a null-aware scalar result.</summary>
[MemoryDiagnoser]
public class ConstantOrNullBenchmarks
{
    /// <summary>Materializes the value for each generated row.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Values() =>
        new Database().Current.QuerySql("SELECT constant_or_null(42, i) AS value FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
