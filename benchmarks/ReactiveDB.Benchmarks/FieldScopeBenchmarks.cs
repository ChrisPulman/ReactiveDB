// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares reading fields through one and two nested subqueries.</summary>
[MemoryDiagnoser]
public class FieldScopeBenchmarks
{
    /// <summary>Reusable snapshot for derived struct reads.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads a nested field from the immediately enclosing row.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Parent() =>
        Snapshot.QuerySql(
            "SELECT (SELECT t.s.child.b) AS n FROM (SELECT struct_pack(child := struct_pack(b := i)) AS s FROM range(256) r(i)) t",
            CancellationToken.None).CountAsync();

    /// <summary>Reads the same field through an extra enclosing scope.</summary>
    /// <returns>Number of projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Grandparent() =>
        Snapshot.QuerySql(
            "SELECT (SELECT (SELECT t.s.child.b)) AS n FROM (SELECT struct_pack(child := struct_pack(b := i)) AS s FROM range(256) r(i)) t",
            CancellationToken.None).CountAsync();
}
