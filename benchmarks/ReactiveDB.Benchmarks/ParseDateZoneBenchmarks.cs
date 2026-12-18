// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized timezone timestamp parsing.</summary>
[MemoryDiagnoser]
public class ParseDateZoneBenchmarks
{
    /// <summary>Materializes numeric-offset timestamps.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Numeric() => new Database().Current.QuerySql(
        "SELECT strptime('2024-01-02 03:04 +02:30','%Y-%m-%d %H:%M %z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes named-zone timestamps.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Named() => new Database().Current.QuerySql(
        "SELECT strptime('2024-07-02 America/New_York','%Y-%m-%d %Z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();
}
