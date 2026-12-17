// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bound temporal addition.</summary>
[MemoryDiagnoser]
public class DateAddBenchmarks
{
    /// <summary>Adds calendar intervals over a thousand rows.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Calendar() => new Database().Current.QuerySql(
        "SELECT date_add(DATE '2024-01-31',INTERVAL (i%12) MONTH) AS d FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();
}
