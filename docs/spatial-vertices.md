# Spatial vertex functions

The loaded spatial extension supports five vertex scalar operations.

| Function | Result |
| --- | --- |
| ST_PointN(geometry, index) | Indexed vertex of a line |
| ST_StartPoint(geometry) | First vertex of a line |
| ST_EndPoint(geometry) | Last vertex of a line |
| ST_NPoints(geometry) | Total stored vertices |
| ST_NumPoints(geometry) | Alias of ST_NPoints |

Indices are one-based. Negative indices count backward: -1 selects the last
vertex. Zero and out-of-range indices return SQL null. Point access returns
null for empty lines and geometries other than lines. Returned points preserve
the source XY, XYZ, XYM or XYZM layout and all ordinate values.

Counts include every polygon ring, ring closure and recursively nested collection
component; empty shapes contribute zero. Null operands propagate SQL null.
The indexed operation accepts CLR Int32 and Int64 SQL integer values; invalid
operand types, arity and null argument evaluators raise FormatException.
Unknown names return no binding. Function names are case insensitive.

Implementation uses immutable managed coordinates and has no native dependencies.
The benchmark binds once over an already parsed geometry and returns the extracted
point. Registration with connection LOAD visibility is performed by the central
spatial dispatcher.

Activate these functions with `LOAD spatial` before querying. `INSTALL spatial` alone does not activate them. Invalid arity or operand types raise SQL format errors. See the [combined SQL examples](spatial-recovered.md).
