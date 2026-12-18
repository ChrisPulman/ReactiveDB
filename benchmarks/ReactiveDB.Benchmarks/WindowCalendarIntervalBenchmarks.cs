// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized calendar window aggregates.</summary>
[MemoryDiagnoser]
public class WindowCalendarIntervalBenchmarks
{
    /// <summary>Aggregates month distances over a daily temporal series.</summary>
    /// <returns>Materialized window results.</returns>
    [Benchmark]
    public async Task<object> CalendarRange() => await new Database().Current.QuerySql(
        "SELECT COUNT(*) OVER (ORDER BY d RANGE BETWEEN INTERVAL 1 MONTH PRECEDING AND INTERVAL 1 MONTH FOLLOWING) AS n"
        + " FROM generate_series(DATE '2020-01-01', DATE '2025-01-01', INTERVAL 1 DAY) t(d)",
        CancellationToken.None).ToArrayAsync();
}
