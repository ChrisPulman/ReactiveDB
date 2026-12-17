// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures symbolic calendar age calculation.</summary>
[MemoryDiagnoser]
public class CalendarAgeBenchmarks
{
    /// <summary>Computes ages over a thousand rows.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Calendar() => new Database().Current.QuerySql(
        "SELECT age(DATE '2025-03-01', DATE '2024-01-31') AS a FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();
}
