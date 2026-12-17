// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures epoch extraction and inverse conversion.</summary>
[MemoryDiagnoser]
public class EpochBenchmarks
{
    /// <summary>Reusable query catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Extracts nanoseconds from generated timestamps.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Nanoseconds() =>
        Snapshot.QuerySql("SELECT epoch_ns(make_timestamp(i)) FROM range(1024) t(i)", CancellationToken.None).CountAsync();

    /// <summary>Converts changing milliseconds to timestamps.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> MillisecondsToTimestamp() =>
        Snapshot.QuerySql("SELECT epoch_ms(i) FROM range(1024) t(i)", CancellationToken.None).CountAsync();
}
