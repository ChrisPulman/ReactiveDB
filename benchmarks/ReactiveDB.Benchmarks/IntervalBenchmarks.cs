// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures interval conversion and normalized comparison.</summary>
[MemoryDiagnoser]
public class IntervalBenchmarks
{
    /// <summary>Runs a parsed interval comparison query.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Compare() =>
        new Database().Current.QuerySql("SELECT INTERVAL '1 month' = INTERVAL '30 days' AS same", CancellationToken.None).SingleAsync();
}
