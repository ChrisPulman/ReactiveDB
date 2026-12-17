// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures extraction of large Gregorian units.</summary>
[MemoryDiagnoser]
public class LargeCalendarBenchmarks
{
    /// <summary>Reads calendar century ordinals.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Century() => new Database().Current.QuerySql(
        "SELECT century(DATE '2024-06-01') FROM range(1024)",
        CancellationToken.None).CountAsync();
}
