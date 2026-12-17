// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures clock field extraction and truncation.</summary>
[MemoryDiagnoser]
public class TimeFieldBenchmarks
{
    /// <summary>Extracts subsecond fields over a thousand rows.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Fields() => new Database().Current.QuerySql(
        "SELECT microsecond(TIME '12:34:56.123456') AS u, date_trunc('millisecond',TIME '12:34:56.123456') AS t FROM range(1024) r(i)",
        CancellationToken.None).CountAsync();
}
