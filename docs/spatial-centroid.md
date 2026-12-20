# Managed planar centroid

`ST_Centroid(geometry)` returns an XY point. Point components have equal weight, segments use length weighted midpoints, and polygons use area weighted triangle centroids with holes subtracted independently of ring orientation. Multi geometries and nested collections combine components by effective dimension: positive area takes precedence over length, which takes precedence over points. Zero area surfaces fall back to their boundaries; zero length paths contribute their first point.

SQL null propagates. Empty input produces `POINT EMPTY`. Invalid argument counts, null argument evaluators, and nongeometry operands are rejected. Unknown geometry kinds and nonfinite XY coordinates are rejected. Nonfinite intermediate moments raise an overflow error.

Moments use compensated sums relative to the first sample. Triangle determinants use translated coordinates and fused products, retaining small extents at large coordinate offsets. Z and M ordinates do not contribute to the planar result.

The operation is registered in the spatial extension. Its focused benchmark invokes a prebound operation on a pre-parsed polygon and materializes the resulting point. The SQL benchmark exercises loaded materialization.

Algorithm reference: [centroid dimension weighting and degenerate fallback](https://libgeos.org/doxygen/classgeos_1_1algorithm_1_1Centroid.html).

Activate these functions with `LOAD spatial` before querying. `INSTALL spatial` alone does not activate them. Invalid arity or operand types raise SQL format errors. See the [combined SQL examples](spatial-recovered.md).
