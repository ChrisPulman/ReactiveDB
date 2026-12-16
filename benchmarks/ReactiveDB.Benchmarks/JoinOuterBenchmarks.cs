// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures correlated outer reads in join predicates.</summary>
[MemoryDiagnoser]
public class JoinOuterBenchmarks
{
    /// <summary>Counts correlated join matches for a hundred outer rows.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Correlated() => new Database().Current.QuerySql(
        "SELECT cutoff,(SELECT COUNT(*) FROM range(1) l(a) JOIN range(10) r(b) ON b<cutoff) AS n FROM range(100) t(cutoff)",
        CancellationToken.None).CountAsync();
}
