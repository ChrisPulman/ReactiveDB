// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures median absolute deviation on generated values.</summary>
[MemoryDiagnoser]
public class MadBenchmarks
{
    /// <summary>Aggregates one thousand numeric observations.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Aggregate() =>
        new Database().Current.QuerySql("SELECT mad(i) AS v FROM range(1024) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Aggregates a computed progression with the same deviations.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Computed() =>
        new Database().Current.QuerySql("SELECT mad(i + 1) AS v FROM range(1024) t(i)", CancellationToken.None).SingleAsync();
}
