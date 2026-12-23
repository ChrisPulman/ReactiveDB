Managed geometry stores immutable coordinate arrays and component arrays. Polygon components are closed LineStrings; other composite shapes contain their corresponding feature type. Empty shapes have empty arrays. WktGeometry parses and formats XY, XYZ, XYM and XYZM features with explicit cancellation and a maximum nesting depth of 64. Malformed, nonfinite and structurally invalid inputs raise FormatException.

The built-in `GEOMETRY` domain supports WKT casts, declarations, metadata and
storage without activating spatial functions. `LOAD spatial` activates the
spatial SQL functions. Values use structural equality and lexicographic
ordering over kind, dimension, coordinates and components. [Geometry
storage](GeometryStorage.md) describes the SQL and durable codec contracts.
