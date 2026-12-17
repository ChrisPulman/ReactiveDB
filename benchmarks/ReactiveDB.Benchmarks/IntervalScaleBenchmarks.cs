// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures interval scaling in SQL projections.</summary>
[MemoryDiagnoser]
public class IntervalScaleBenchmarks
{
    /// <summary>Reusable query catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Multiplies a mixed interval by a changing integer.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> IntegerMultiply() =>
        Snapshot.QuerySql("SELECT INTERVAL '1 month 2 days 3 microseconds' * i FROM range(1024) t(i)", CancellationToken.None).CountAsync();

    /// <summary>Divides a mixed interval by a fractional numeric value.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> FractionalDivide() =>
        Snapshot.QuerySql("SELECT INTERVAL '1 month 2 days 3 microseconds' / (i + 0.5) FROM range(1024) t(i)", CancellationToken.None).CountAsync();
}
