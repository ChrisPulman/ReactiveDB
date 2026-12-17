// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized calendar series generation.</summary>
[MemoryDiagnoser]
public class ScalarTemporalSeriesBenchmarks
{
    /// <summary>Materializes an hourly timestamp progression.</summary>
    /// <returns>Generated rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Hourly() => new Database().Current.QuerySql(
        "SELECT range(TIMESTAMP '2024-01-01', TIMESTAMP '2024-02-01', INTERVAL 1 HOUR) AS xs",
        CancellationToken.None).ToArrayAsync();
}
