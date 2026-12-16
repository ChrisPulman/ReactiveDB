// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equivalent correlated order keys over generated input.</summary>
[MemoryDiagnoser]
public class OrderedOuterBenchmarks
{
    /// <summary>Reusable catalog for both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Resolves the enclosing column by alias.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Qualified() =>
        Snapshot.QuerySql(
            "SELECT (SELECT first(j ORDER BY abs(j - a.i), j) FROM range(64) b(j)) AS nearest FROM range(64) a(i)",
            CancellationToken.None).CountAsync();

    /// <summary>Resolves the same order key through the enclosing scope.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Unqualified() =>
        Snapshot.QuerySql(
            "SELECT (SELECT first(j ORDER BY abs(j - i), j) FROM range(64) b(j)) AS nearest FROM range(64) a(i)",
            CancellationToken.None).CountAsync();
}
