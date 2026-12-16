// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equivalent moving totals on consecutive unique keys.</summary>
[MemoryDiagnoser]
public class FrameBenchmarks
{
    /// <summary>Catalog for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Advances the frame by physical position.</summary>
    /// <returns>Last moving total.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Rows() =>
        Snapshot.QuerySql("SELECT SUM(i) OVER (ORDER BY i ROWS 99 PRECEDING) AS total FROM range(10000) t(i)", CancellationToken.None).LastAsync();

    /// <summary>Advances the frame by peer groups.</summary>
    /// <returns>Last moving total.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Groups() =>
        Snapshot.QuerySql("SELECT SUM(i) OVER (ORDER BY i GROUPS 99 PRECEDING) AS total FROM range(10000) t(i)", CancellationToken.None).LastAsync();

    /// <summary>Advances the frame by key distance.</summary>
    /// <returns>Last moving total.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Range() =>
        Snapshot.QuerySql("SELECT SUM(i) OVER (ORDER BY i RANGE 99 PRECEDING) AS total FROM range(10000) t(i)", CancellationToken.None).LastAsync();
}
