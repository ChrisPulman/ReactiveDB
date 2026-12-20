// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recovered operations through loaded SQL and materialization.</summary>
[MemoryDiagnoser]
public class RecoveredSpatialSqlBenchmarks
{
    /// <summary>Materializes bounds, centroid, transformations and vertices.</summary>
    /// <returns>The inserted row count.</returns>
    [Benchmark]
    public async ValueTask<long> Materialize()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        return await database.ExecuteSqlAsync(
            """
            CREATE TABLE recovered AS
            SELECT ST_XMin(g) AS xmin, ST_XMax(g) AS xmax,
                   ST_YMin(g) AS ymin, ST_YMax(g) AS ymax,
                   ST_AsText(ST_Envelope(g)) AS envelope,
                   ST_AsText(ST_Centroid(g)) AS centroid,
                   ST_AsText(ST_FlipCoordinates(g)) AS flipped,
                   ST_AsText(ST_Reverse(g)) AS reversed,
                   ST_AsText(ST_PointN(g,-1)) AS vertex,
                   ST_AsText(ST_StartPoint(g)) AS first_vertex,
                   ST_AsText(ST_EndPoint(g)) AS last_vertex,
                   ST_NPoints(g) AS vertex_count, ST_NumPoints(g) AS alias_count
            FROM (SELECT ST_GeomFromText('LINESTRING (0 0,4 0,4 8)') AS g FROM range(64)) shapes
            """,
            CancellationToken.None);
    }
}
