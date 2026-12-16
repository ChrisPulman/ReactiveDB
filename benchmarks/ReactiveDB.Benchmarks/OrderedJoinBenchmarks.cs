// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures equivalent projections over two integer sequences.</summary>
[MemoryDiagnoser]
public class OrderedJoinBenchmarks
{
    /// <summary>Catalog for generated inputs.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Ascending join input.</summary>
    /// <returns>Output cardinality.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Ascending() =>
        Snapshot.QuerySql("SELECT a.x, b.y FROM range(1024) a(x) ASOF LEFT JOIN range(1024) b(y) ON a.x >= b.y", CancellationToken.None).CountAsync();

    /// <summary>Descending join input.</summary>
    /// <returns>Output cardinality.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Descending() =>
        Snapshot.QuerySql("SELECT a.x, b.y FROM range(1024) a(x) ASOF LEFT JOIN range(1023, -1, -1) b(y) ON a.x >= b.y", CancellationToken.None).CountAsync();

    /// <summary>Positional join input.</summary>
    /// <returns>Output cardinality.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Positional() =>
        Snapshot.QuerySql("SELECT a.x, b.y FROM range(1024) a(x) POSITIONAL JOIN range(1024) b(y)", CancellationToken.None).CountAsync();

    /// <summary>Equality join input.</summary>
    /// <returns>Output cardinality.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Equality() =>
        Snapshot.QuerySql("SELECT a.x, b.y FROM range(1024) a(x) JOIN range(1024) b(y) ON a.x = b.y", CancellationToken.None).CountAsync();
}
