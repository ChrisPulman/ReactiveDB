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

Geometry equality and ordering are structural. They compare shape kind,
coordinate dimension, coordinate sequences and child geometries in
lexicographic order. Component order is significant. This is a structural
comparison contract, so use the appropriate spatial operations for geometric
relationships. Grouping, distinct values and keys use the same structural
value semantics.

Persisted geometry values use the extension identifier `spatial.geometry`,
version `1`, and a little-endian WKB payload. Journal and checkpoint recovery
use the registered codec, including for supported nested values. An unknown
extension identifier or unsupported codec version causes recovery to fail with `InvalidDataException`. Keep readers that
understand the stored extension version available when exchanging database
files. See [managed geometry](managed-geometry.md) for the in-memory shape and
WKT limits.
