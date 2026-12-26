# Geometry columns and storage

`GEOMETRY` is a built-in registered extension domain. Its declaration,
metadata, WKT casts and storage are available without loading spatial
functions. The following SQL creates and populates a geometry column using WKT.

```sql
CREATE TABLE places (id INTEGER, shape GEOMETRY);
INSERT INTO places VALUES (1, 'POINT (1 2)'), (2, NULL);
SELECT id, CAST(shape AS VARCHAR) AS wkt FROM places ORDER BY id;
```

`CAST(text AS GEOMETRY)` parses WKT, while `CAST(geometry AS VARCHAR)`
formats it. Invalid WKT raises `FormatException`. `TRY_CAST` returns NULL
for a failed conversion. SQL NULL remains distinct from an empty geometry.
Declarations and casts also work in supported nested collections and structs.
Load the spatial functions before calling `ST_AsText`.

```sql
LOAD spatial;
SELECT ST_AsText(shape) FROM places WHERE id = 1;
-- 'POINT (1 2)'
```

The linear-referencing functions use the total XY length of a line. Fractions
range from `0` at the start to `1` at the end. Interpolated coordinates
preserve and interpolate Z and M ordinates when present.

```sql
SELECT ST_AsText(ST_LineInterpolatePoint(CAST('LINESTRING (0 0, 10 0)' AS GEOMETRY), 0.5));
-- 'POINT (5 0)'

SELECT ST_AsText(ST_LineSubstring(CAST('LINESTRING (0 0, 10 0)' AS GEOMETRY), 0.2, 0.8));
-- 'LINESTRING (2 0, 8 0)'

SELECT ST_LineLocatePoint(CAST('LINESTRING (0 0, 10 0)' AS GEOMETRY),
                          CAST('POINT (7 3)' AS GEOMETRY));
-- 0.7
```

`ST_LineLocatePoint` returns the fraction along the line closest to the point;
if multiple locations are equally close, it returns the first. For an empty
line, interpolation and substring return empty geometries of the appropriate
type, while locate returns `NULL`. An empty search point also gives `NULL`.
Equal substring fractions return a point. For a nonempty route of zero XY
length, interpolation and substring return the first point and locate returns
zero for any nonempty search point.
Fractions outside `[0, 1]` and substring ranges with the start after the end
are rejected.

Geometry equality and ordering are structural. They compare shape kind,
coordinate dimension, coordinate sequences and child geometries in
lexicographic order. Component order is significant. This is a structural
comparison contract, so use the appropriate spatial operations for geometric
relationships. Grouping, distinct values and keys use the same structural
value semantics.

Persisted geometry values use the extension identifier `spatial.geometry`,
version `1`, and a little-endian WKB payload. Journal and checkpoint recovery
use the registered codec, including for supported nested values. A value with an
unknown identifier or a newer version does not prevent opening. Its bytes are
kept, and only reading it fails with `ExtensionCodecUnavailableException`. An
empty identifier, an invalid version or a corrupt payload makes recovery fail with
`InvalidDataException`. Keep readers that understand the stored extension
version available when exchanging database files. Applications can add their own
types with [extension codecs](ExtensionCodecs.md). See [managed geometry](managed-geometry.md) for the in-memory shape and
WKT limits.
