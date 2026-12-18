# Point and surface predicates

The internal GeometryPointPredicates helper evaluates XY positions against polygons and multipolygons. Contains excludes shell and hole boundaries; Intersects includes both. Hole interiors are excluded. Empty, malformed, nonfinite and zero-area rings produce no match.

Ring envelopes reject distant points before exact binary64 determinant arithmetic. Exact integer arithmetic preserves distinctions between adjacent floating point values without an arbitrary distance tolerance. Z and M do not affect planar relationships. This helper does not validate self intersections or overlapping polygon components.

Bounded integral XY coordinates in [-2^40, 2^40] use allocation-free Int128 area and determinant calculations. With at most Int32.MaxValue positions, accumulated doubled area remains below 2^112. Fractional and larger ordinates retain the exact binary64 fallback. A .NET 11 ShortRun with the in-process toolchain measured 316.2 ns and zero allocated bytes for the square interior Contains benchmark; short-run timing has substantial uncertainty.
