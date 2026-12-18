// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures activated public spatial SQL materialization.</summary>
[MemoryDiagnoser]
public class LoadedSpatialBenchmarks
{
    /// <summary>Transforms points into a materialized table.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    public async ValueTask<long> Transform()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        return await database.ExecuteSqlAsync(
            "CREATE TABLE projected AS SELECT ST_AsText(ST_Transform(ST_Point(i,1),'EPSG:4326','EPSG:3857')) AS geometry FROM range(64) t(i)",
            CancellationToken.None);
    }
}
