# Spatial bounds

`ST_XMin(geometry)`, `ST_XMax(geometry)`, `ST_YMin(geometry)` and `ST_YMax(geometry)` return the minimum or maximum planar ordinate across every position of a managed geometry, including rings, multipart shapes and nested collections. Z and M ordinates do not affect bounds. Null inputs and shapes containing no positions produce SQL null.

`ST_Envelope(geometry)` constructs an XY bounding geometry. An empty shape produces `POINT EMPTY`; coincident bounds produce a point; other bounds produce a closed five-position polygon. Zero-width or zero-height bounds retain the polygon representation with coincident corners. Null inputs produce SQL null.

For example, the line `LINESTRING (-3 8,5 -2)` has X bounds -3 and 5 and Y bounds -2 and 8. Its envelope is `POLYGON ((-3 -2, 5 -2, 5 8, -3 8, -3 -2))`.

Each function accepts one geometry argument. Text and other operand types, invalid components and nonfinite XY positions are rejected. Traversal is iterative and limited to 1,000,000 combined components and positions per evaluation, including empty components. This bounds both work and auxiliary storage without consuming the call stack for nested collections.

Activate these functions with `LOAD spatial` before querying. `INSTALL spatial` alone does not activate them. Invalid arity or operand types raise SQL format errors. See the [combined SQL examples](spatial-recovered.md).
