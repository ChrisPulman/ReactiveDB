// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures keyed and mixed mutually recursive components.</summary>
[MemoryDiagnoser]
public class KeyedCycleBenchmarks
{
    /// <summary>Reusable catalog for recursive queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Accumulates one key in each member.</summary>
    /// <returns>Number of final rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Keyed() =>
        Snapshot.QuerySql(
            "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 255), "
            + "b(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 255) SELECT id, v FROM a",
            CancellationToken.None).CountAsync();

    /// <summary>Reduces payloads without reading intermediate aggregates.</summary>
    /// <returns>Number of final keyed rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Reduced() =>
        Snapshot.QuerySql(
            "WITH RECURSIVE a(id, v) USING KEY (id, AVG(v)) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 255), "
            + "b(id, v) USING KEY (id, AVG(v)) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 255) SELECT id, v FROM a",
            CancellationToken.None).CountAsync();

    /// <summary>Accumulates keyed state alongside an unkeyed member.</summary>
    /// <returns>Number of final keyed rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Mixed() =>
        Snapshot.QuerySql(
            "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 255), "
            + "b(id, v) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 255) SELECT id, v FROM a",
            CancellationToken.None).CountAsync();
}
