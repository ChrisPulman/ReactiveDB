// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares grouping by an expression and its projection alias.</summary>
[MemoryDiagnoser]
public class GroupingAliasesBenchmarks
{
    /// <summary>Series catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Groups using the repeated expression.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Expression() =>
        Snapshot.QuerySql("SELECT i % 8 AS bucket, COUNT(*) AS total FROM range(4096) t(i) GROUP BY i % 8", CancellationToken.None).CountAsync();

    /// <summary>Groups using the projection alias.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Alias() =>
        Snapshot.QuerySql("SELECT i % 8 AS bucket, COUNT(*) AS total FROM range(4096) t(i) GROUP BY bucket", CancellationToken.None).CountAsync();
}
