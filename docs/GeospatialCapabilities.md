# Geospatial capabilities

This matrix records the managed geospatial surface in this checkout against the
spatial and adapter targets in [the technical specification](../TechnicalSpecification.md).
An implemented row describes the named surface and its stated limits. Partial
means that the supported subset is usable but does not complete the target.
The linked source and tests are evidence of implementation and exercised
behavior, not a claim of interoperability with every external implementation.

## Engine surface

| Capability | Status | Available behavior and limits | Evidence |
| --- | --- | --- | --- |
| Geometry domain | Implemented subset | `GEOMETRY` columns, metadata, WKT casts and supported nested values are available without loading spatial functions. SQL NULL and an empty geometry are distinct. The managed geometry representation and text and binary codecs are internal rather than public geometry object APIs. | [Geometry storage](GeometryStorage.md), [storage DDL tests](../tests/ReactiveDB.Tests/GeometryStorageDdlTests.cs), [managed geometry](../src/ReactiveDB/ManagedGeometry.cs) |
| Shape model | Implemented subset | Point, line string, polygon, multipoint, multilinestring, multipolygon and geometry collection are represented, including empty shapes, polygon rings and holes. XY, XYZ, XYM and XYZM layouts are supported where the encoding permits them. Coordinates must be finite apart from the binary encoding of an empty point. | [WKT tests](../tests/ReactiveDB.Tests/WktGeometryTests.cs), [WKB tests](../tests/ReactiveDB.Tests/WkbGeometryTests.cs), [geometry model](managed-geometry.md) |
| Activation | Implemented subset | `LOAD spatial` activates the statically bundled SQL functions for the database. Installation alone does not activate them. `GEOMETRY` declarations and WKT casts have a separate availability boundary. | [Spatial load behavior](spatial-load-bindings.md), [activation tests](../tests/ReactiveDB.Tests/GeometryStorageActivationTests.cs), [function registry](../src/ReactiveDB/DatabaseExtensionFactory.cs) |
| Value comparison | Implemented subset | Equality, hashing and ordering are structural over kind, dimensions, coordinates and ordered components. Grouping, distinct and keys use those value semantics. This does not establish topological equality. | [Storage comparison tests](../tests/ReactiveDB.Tests/GeometryStorageComparerTests.cs), [grouping tests](../tests/ReactiveDB.Tests/GeometryStorageGroupingTests.cs) |
| Durability | Implemented subset | Journal and checkpoint values use extension identifier `spatial.geometry`, codec version 1 and a little-endian WKB payload. Values with an unknown identifier or a newer version are kept, and only reading them fails. Corrupt payloads fail recovery. Supported nested values retain the same codec boundary. | [Geometry storage](GeometryStorage.md), [checkpoint tests](../tests/ReactiveDB.Tests/GeometryStorageCheckpointTests.cs), [journal tests](../tests/ReactiveDB.Tests/GeometryStorageJournalTests.cs), [corruption tests](../tests/ReactiveDB.Tests/GeometryStorageCorruptionTests.cs) |
| Public envelope index | Partial | `SpatialEnvelope` and `SpatialEnvelopeIndex<TKey>` expose a finite closed XY envelope and an immutable in-memory snapshot of unique keyed envelopes. Search includes touching bounds and returns candidate keys in stable packing order. The caller must apply any exact geometry predicate. | [Envelope index](spatial-envelope-index.md), [index tests](../tests/ReactiveDB.Tests/SpatialEnvelopeIndexTests.cs), [public index source](../src/ReactiveDB/SpatialEnvelopeIndex.cs) |

## Text and binary interchange

| Representation | Read and write surface | Limits and gaps | Evidence |
| --- | --- | --- | --- |
| WKT | `CAST` between text and `GEOMETRY`, plus loaded `ST_GeomFromText` and `ST_AsText` | WKT formatting is canonical. Parsing supports the shape and ordinate layouts above and limits nesting to 64 levels. Malformed and structurally invalid input is rejected. | [WKT source](../src/ReactiveDB/WktGeometry.cs), [WKT tests](../tests/ReactiveDB.Tests/WktGeometryTests.cs) |
| WKB | Loaded `ST_GeomFromWKB`, `ST_AsWKB` and `ST_AsBinary` | Input accepts either byte order and output is little-endian. ISO dimensional type offsets are supported. Input and output are limited to 16 MiB and nesting to 64 levels. SRID-bearing extensions are unsupported. Geometry and binary values are not implicitly interchangeable. | [Binary functions](spatial-binary.md), [WKB tests](../tests/ReactiveDB.Tests/WkbGeometryTests.cs), [explicit conversion tests](../tests/ReactiveDB.Tests/GeometryStorageBlobTests.cs) |
| GeoJSON | Loaded `ST_GeomFromGeoJSON` and `ST_AsGeoJSON` | Geometry objects only, including collections and polygon holes, with XY or XYZ positions. Feature and feature-collection documents and measured coordinates are outside this codec. Input and output are limited to 16 MiB and JSON nesting to 64 levels. | [GeoJSON codec](geometry-geojson-codec.md), [codec tests](../tests/ReactiveDB.Tests/GeometryGeoJsonCodecTests.cs), [SQL tests](../tests/ReactiveDB.Tests/SqlSpatialGeoJsonTests.cs) |
| CSV and JSON COPY | Geometry columns are exported as WKT text and can be imported into declared geometry columns. JSON array and JSONL are covered. | This is textual value interchange, not a GeoJSON feature export or a geospatial file driver. | [COPY geometry tests](../tests/ReactiveDB.Tests/GeometryStorageExportTests.cs) |
| Geospatial file drivers | Not supported | No format-specific geospatial driver catalog or dedicated Shapefile, GeoPackage or GeoParquet integration is advertised by this surface. Explicit WKT or WKB values can be handled using the supported general-purpose transports and functions. | [Interchange inventory](InterchangeInventory.md), [binary functions](spatial-binary.md) |

## Query and calculation surface

| Capability | Status | Available behavior and limits | Evidence |
| --- | --- | --- | --- |
| Construction and inspection | Implemented subset | `ST_Point` constructs finite XY points. `ST_X`, `ST_Y`, `ST_GeometryType` and `ST_IsEmpty` inspect geometries. Coordinate access requires a point and returns NULL for an empty point. | [Scalar implementation](../src/ReactiveDB/SqlSpatial.cs), [SQL integration tests](../tests/ReactiveDB.Tests/SqlSpatialIntegrationTests.cs) |
| Planar measurements and bounds | Implemented subset | `ST_Area`, `ST_Perimeter` and `ST_Length` use Cartesian XY coordinate units. `ST_XMin`, `ST_XMax`, `ST_YMin`, `ST_YMax`, `ST_Envelope` and `ST_Centroid` operate on managed shapes. Empty and degenerate behavior is described in the linked operation documentation. | [Measurements](spatial-measurements.md), [bounds](spatial-bounds.md), [centroid](spatial-centroid.md), [measurement tests](../tests/ReactiveDB.Tests/SqlSpatialMeasurementsTests.cs) |
| Coordinate and vertex operations | Implemented subset | `ST_FlipCoordinates`, `ST_Reverse`, `ST_PointN`, `ST_StartPoint`, `ST_EndPoint`, `ST_NPoints` and `ST_NumPoints` are available. Vertex selection applies to lines and preserves extra ordinates. Counts include ring closure positions. | [Vertex operations](spatial-vertices.md), [flip and reverse](spatial-flip.md), [vertex tests](../tests/ReactiveDB.Tests/SqlSpatialVerticesTests.cs) |
| Planar predicates | Partial | `ST_Contains` and `ST_Within` support polygon or multipolygon against a point. `ST_Intersects` supports those pairs in either order and point against point. Contains and Within exclude shell and hole boundaries, while Intersects includes them. Other shape pairs are rejected. | [Point predicates](spatial-point-predicates.md), [predicate tests](../tests/ReactiveDB.Tests/SqlSpatialPredicatesTests.cs) |
| Coordinate transformation | Partial | `ST_Transform` supports the geographic and web-mercator pair `EPSG:4326` and `EPSG:3857`, including the optional axis-order argument. Geometry structure and extra ordinates are retained. Other coordinate systems and invalid coordinates are rejected. The geometry value does not carry SRID metadata. | [Transformation contract](spatial-transform.md), [transform tests](../tests/ReactiveDB.Tests/SqlSpatialTransformTests.cs) |
| Ellipsoidal distance | Partial | `ST_Distance_Spheroid` and `ST_DWithin_Spheroid` accept points with longitude X and latitude Y in degrees and return distance or proximity in metres. The declared ellipsoids are WGS84 and GRS80. SQL NULL propagates and empty-point behavior is operation-specific. | [Spheroid functions](sql-spheroid.md), [geodesic tests](../tests/ReactiveDB.Tests/EllipsoidGeodesicTests.cs) |
| Spatial joins and indexes | Partial | An internal join component uses envelope candidates followed by a supplied exact predicate. It is not a SQL spatial join operator or transactional SQL spatial index. Indexed and sequential equivalence is exercised at component level. | [Join implementation](../src/ReactiveDB/SpatialJoin.cs), [join tests](../tests/ReactiveDB.Tests/SpatialJoinTests.cs), [interchange inventory](InterchangeInventory.md) |

The SQL functions above accept SQL NULL according to their documented operation
contracts. Unsupported operand kinds, invalid coordinates and malformed input
are rejected rather than repaired silently. Structural validation does not
establish general polygon topology validity. The point-predicate helper does
not validate self-intersections or overlapping polygon components.

## Remaining qualification

The spatial target remains partial. General geometry-pair predicates and
topological equality, broader coordinate reference systems and datum grids,
SQL spatial indexes and indexed spatial joins, and format-specific driver
discovery remain open. WKB does not carry SRID metadata in this implementation.
The public envelope index is an in-memory candidate index and is not maintained
with database transactions.

The [packaged spatial smoke checks](../samples/Smoke/SpatialChecks.cs) exercise
the bundled SQL surface. The linked tests cover their named cases. They do not
by themselves establish every platform, external format, or release target.
