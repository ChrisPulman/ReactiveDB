# Loaded spatial functions

Run `LOAD spatial` on the database before querying spatial expressions. Installation alone leaves the functions unavailable. Activation applies to both SELECT expressions and WHERE predicates.

The loaded service includes WKT, WKB and GeoJSON conversion, planar measurements, point predicates, EPSG:4326/EPSG:3857 forward and inverse transformations, and ellipsoidal point distance and proximity. Spatial operands propagate SQL NULL.

It also includes [planar bounds, envelopes, centroids, coordinate flipping, reversal and vertex access](spatial-recovered.md). These operations share the same activation boundary.

```sql
LOAD spatial;
SELECT ST_AsText(ST_Transform(ST_Point(1,2),'EPSG:4326','EPSG:3857'));
SELECT i FROM range(2) t(i)
WHERE ST_DWithin_Spheroid(ST_Point(i,0),ST_Point(0,0),0);
```

Transforms accept an optional always_xy flag (true by default). Spheroid distance uses longitude then latitude and returns metres; proximity accepts a nonnegative distance in metres. The optional ellipsoid name is WGS84 or GRS80.
