// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ordering window output by hidden source keys.</summary>
[MemoryDiagnoser]
public class WindowSourceOrderBenchmarks
{
    /// <summary>Orders a thousand window rows.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Hidden() => new Database().Current.QuerySql(
        "SELECT row_number() OVER (ORDER BY i) AS n FROM range(1024) t(i) ORDER BY i DESC",
        CancellationToken.None).CountAsync();
}
