// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct conditional expansion and expansion through a derived table.</summary>
[MemoryDiagnoser]
public class ConditionalUnnestBenchmarks
{
    /// <summary>Projection with three conditionally populated fields.</summary>
    private const string Choice = "IF(i % 2 = 0, struct_pack(a := i, b := i + 1, c := i + 2), NULL)";

    /// <summary>Input snapshot for generated rows.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Expands each materialized derived struct.</summary>
    /// <returns>Result count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Derived() =>
        Snapshot.QuerySql($"SELECT s.* FROM (SELECT {Choice} AS s FROM range(1024) t(i)) q", CancellationToken.None).CountAsync();

    /// <summary>Expands the conditional expression inline.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Direct() =>
        Snapshot.QuerySql($"SELECT unnest({Choice}) FROM range(1024) t(i)", CancellationToken.None).CountAsync();
}
