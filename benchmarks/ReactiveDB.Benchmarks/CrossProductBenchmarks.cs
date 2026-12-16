// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures three-component cross products.</summary>
[MemoryDiagnoser]
public class CrossProductBenchmarks
{
    /// <summary>Computes oriented products over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Cross() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT array_cross_product([i,0,1],[0,1,i]) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
