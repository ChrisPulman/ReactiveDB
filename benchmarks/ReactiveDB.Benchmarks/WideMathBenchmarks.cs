// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures 128-bit scalar arithmetic.</summary>
[MemoryDiagnoser]
public class WideMathBenchmarks
{
    /// <summary>Calculates wide expressions without durable storage.</summary>
    /// <returns>Row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Wide() => new Database().Current.QuerySql(
        "SELECT (i::HUGEINT * 1000000000) + 1 AS v FROM range(1024) r(i)",
        CancellationToken.None).CountAsync();
}
