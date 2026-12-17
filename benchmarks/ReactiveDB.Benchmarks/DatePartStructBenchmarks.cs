// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures structured temporal field extraction.</summary>
[MemoryDiagnoser]
public class DatePartStructBenchmarks
{
    /// <summary>Extracts year and month into one structured value.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Fields() => new Database().Current.QuerySql(
        "SELECT date_part(['year','month'], DATE '2024-03-02') AS p FROM range(1024)",
        CancellationToken.None).CountAsync();
}
