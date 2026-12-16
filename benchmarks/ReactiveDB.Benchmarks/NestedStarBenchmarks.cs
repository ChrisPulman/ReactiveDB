// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two projections over the same nested values.</summary>
[MemoryDiagnoser]
public class NestedStarBenchmarks
{
    /// <summary>Reusable nested input.</summary>
    private const string Source = " FROM (SELECT struct_pack(child := struct_pack(a := i, b := i + 1)) AS s FROM range(1024) r(i)) t";

    /// <summary>Snapshot shared between projections.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Reads each field by name.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Explicit() =>
        Snapshot.QuerySql($"SELECT s.child.a AS a, s.child.b AS b{Source}", CancellationToken.None).CountAsync();

    /// <summary>Expands the same fields by schema.</summary>
    /// <returns>Projected row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Wildcard() =>
        Snapshot.QuerySql($"SELECT s.child.*{Source}", CancellationToken.None).CountAsync();
}
