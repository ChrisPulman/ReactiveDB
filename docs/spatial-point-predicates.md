# Spatial point predicates

The scalar binder supports two geometry operands for ST_Contains(surface, point),
ST_Within(point, surface), and ST_Intersects in either order. Surfaces may be
polygons or multipolygons. Intersects also compares two points by XY equality, ignoring Z and M; empty points never intersect. Contains and Within exclude shell and hole boundaries;
Intersects includes those boundaries. Hole interiors and empty shapes return false.
Coordinates use planar XY relationships.

SQL null operands return null. Unsupported geometry pairs and nongeometry operands
raise FormatException, as do calls with any argument count other than two.
The binder returns null for unknown function names so other binders can handle them.
