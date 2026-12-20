// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact timezone parsing for batched nanosecond inputs.</summary>
[MemoryDiagnoser]
public class ParseNanosecondZoneBenchmarks
{
    /// <summary>Materializes fractional seconds preceding a numeric offset.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> FractionBeforeOffset() => new Database().Current.QuerySql(
        "SELECT strptime('2024-01-02 03:04:05.123456789+02:30','%c.%n%z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes a fractional suffix following the offset.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> FractionAfterOffset() => new Database().Current.QuerySql(
        "SELECT strptime('2024-01-02 03:04:05+02:30.123456789','%c%z.%n') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();
}
