// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mutually recursive generations with and without duplicate tracking.</summary>
[MemoryDiagnoser]
public class MutualRecursionBenchmarks
{
    /// <summary>Reusable catalog for recursive queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Generates mutually recursive rows using UNION ALL.</summary>
    /// <returns>Number of rows from the first relation.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> All() =>
        Snapshot.QuerySql(
            "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 255), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 255) SELECT n FROM a",
            CancellationToken.None).CountAsync();

    /// <summary>Generates mutually recursive rows with per-relation duplicate tracking.</summary>
    /// <returns>Number of rows from the first relation.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Distinct() =>
        Snapshot.QuerySql(
            "WITH RECURSIVE a(n) AS (SELECT 0 UNION SELECT n + 1 FROM b WHERE n < 255), "
            + "b(n) AS (SELECT 0 UNION SELECT n + 1 FROM a WHERE n < 255) SELECT n FROM a",
            CancellationToken.None).CountAsync();
}
