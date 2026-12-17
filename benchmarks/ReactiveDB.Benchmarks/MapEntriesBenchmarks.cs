// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct lookup with lookup after a map entry round trip.</summary>
[MemoryDiagnoser]
public class MapEntriesBenchmarks
{
    /// <summary>Reads a value directly.</summary>
    /// <returns>Projected value.</returns>
    [Benchmark(Baseline = true)]
    public async Task<object?> Direct()
    {
        var row = await new Database().Current.QuerySql("SELECT map([100,5],[42,NULL])[100] AS result", CancellationToken.None).SingleAsync();
        return row["result"];
    }

    /// <summary>Reads the same value after an entry round trip.</summary>
    /// <returns>Projected value.</returns>
    [Benchmark]
    public async Task<object?> RoundTrip()
    {
        var row = await new Database().Current.QuerySql("SELECT map_from_entries(map_entries(map([100,5],[42,NULL])))[100] AS result", CancellationToken.None).SingleAsync();
        return row["result"];
    }
}
