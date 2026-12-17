// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ISO field extraction over generated rows.</summary>
[MemoryDiagnoser]
public class IsoCalendarBenchmarks
{
    /// <summary>Reads ISO week and year fields.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Extract() => new Database().Current.QuerySql(
        "SELECT yearweek(DATE '2021-01-01') FROM range(1024)",
        CancellationToken.None).CountAsync();
}
