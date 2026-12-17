// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized map merging and membership projections.</summary>
[MemoryDiagnoser]
public class MapCombineBenchmarks
{
    /// <summary>Merges overlapping maps and consumes the projected results.</summary>
    /// <returns>Materialized output.</returns>
    [Benchmark]
    public async Task<object?> Merge()
    {
        var row = await new Database().Current.QuerySql("SELECT map_concat(map(['a','b'],[1,2]),map(['b','c'],[9,3])) AS result", CancellationToken.None).SingleAsync();
        return row["result"];
    }
}
