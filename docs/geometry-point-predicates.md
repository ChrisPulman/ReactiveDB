# Point and surface predicates

The internal GeometryPointPredicates helper evaluates XY positions against polygons and multipolygons. Contains excludes shell and hole boundaries; Intersects includes both. Hole interiors are excluded. Empty, malformed, nonfinite and zero-area rings produce no match.

Ring envelopes reject distant points before exact binary64 determinant arithmetic. Exact integer arithmetic preserves distinctions between adjacent floating point values without an arbitrary distance tolerance. Z and M do not affect planar relationships. This helper does not validate self intersections or overlapping polygon components.
