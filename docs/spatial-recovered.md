# Bounds, centroids, transformations and vertices

These managed spatial functions are bundled and become available after loading the extension:

```sql
LOAD spatial;
CREATE TABLE shapes AS
SELECT ST_GeomFromText('LINESTRING (0 0,4 0)') AS geometry;

SELECT ST_XMin(geometry) AS xmin, ST_XMax(geometry) AS xmax,
       ST_YMin(geometry) AS ymin, ST_YMax(geometry) AS ymax,
       ST_AsText(ST_Envelope(geometry)) AS envelope_text,
       ST_AsText(ST_Centroid(geometry)) AS centroid_text,
       ST_AsText(ST_FlipCoordinates(geometry)) AS flipped_text,
       ST_AsText(ST_Reverse(geometry)) AS reversed_text,
       ST_AsText(ST_PointN(geometry,-1)) AS indexed_vertex,
       ST_AsText(ST_StartPoint(geometry)) AS first_vertex,
       ST_AsText(ST_EndPoint(geometry)) AS last_vertex,
       ST_NPoints(geometry) AS vertex_count,
       ST_NumPoints(geometry) AS alias_count
FROM shapes;
```

The line has bounds X=[0,4], Y=[0,0], centroid `POINT (2 0)`, first vertex `POINT (0 0)`, last vertex `POINT (4 0)` and two stored positions. Its envelope is a polygon with coincident corners because its height is zero. Coordinate flipping produces `LINESTRING (0 0, 0 4)`; reversal produces `LINESTRING (4 0, 0 0)`.

All functions propagate SQL null. Empty bounds produce null extrema and an empty point envelope; an empty centroid is an empty point. Vertex selection is defined for lines and returns null for other kinds or invalid indices. Counts include ring closures. Results use planar coordinates; centroid and envelope produce XY output, while selected vertices, flipping and reversal preserve Z and M.

See [bounds](spatial-bounds.md), [centroids](spatial-centroid.md), [coordinate transformations](spatial-flip.md) and [vertices](spatial-vertices.md) for details and edge cases.

The focused benchmark classes measure prebound operations. `RecoveredSpatialSqlBenchmarks` measures `LOAD spatial` and materialization of all 13 functions over 64 rows. Run it with:

```powershell
dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*RecoveredSpatialSqlBenchmarks*' --job Dry
```

Dry jobs verify benchmark execution; they do not provide stable performance comparisons.
