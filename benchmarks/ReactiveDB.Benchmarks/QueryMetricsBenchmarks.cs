// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures snapshot query enumeration with metrics disabled.</summary>
[MemoryDiagnoser]
public class QueryMetricsBenchmarks
{
    /// <summary>Materializes query rows.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<long> Enumerate()
    {
        long count = 0;
        await foreach (var row in new Database().Current.QuerySql("SELECT i FROM range(1024) r(i)", CancellationToken.None))
        {
            if (row["i"] is not null)
            {
                count++;
            }
        }

        return count;
    }
}
