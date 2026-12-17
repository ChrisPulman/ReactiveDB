// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated and changing date parsing layouts.</summary>
[MemoryDiagnoser]
public class ParseDateBenchmarks
{
    /// <summary>Reuses a single cached layout.</summary>
    /// <returns>Output count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Repeated() => new Database().Current.QuerySql(
        "SELECT strptime('2024-02-29','%Y-%m-%d') AS d FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();

    /// <summary>Alternates layouts to exercise cache replacement.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Changing() => new Database().Current.QuerySql(
        "SELECT strptime(CASE WHEN i%2=0 THEN '2024-02-29' ELSE '29/02/2024' END, "
        + "CASE WHEN i%2=0 THEN '%Y-%m-%d' ELSE '%d/%m/%Y' END) AS d FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();
}
