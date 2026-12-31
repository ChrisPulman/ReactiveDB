# Spatial planar predicates

`ST_Contains(a, b)`, `ST_Within(b, a)` and `ST_Intersects(a, b)` accept every
combination of point, line string, polygon, multipoint, multilinestring,
multipolygon and nested geometry collection. Relationships use planar XY
coordinates; Z and M do not affect them. These operations are distinct from
structural geometry equality.

Intersects includes shared boundary positions. Contains requires every position
of the second geometry to belong to the first, and some interior position of
the second to lie in the interior of the first. Consequently a polygon contains
itself, a line contains its interior points and proper subsegments, and a polygon
does not contain a line lying solely on its boundary. A point on a shell or hole
boundary intersects the polygon but is not contained. Hole interiors do not
belong to the polygon. Within reverses the containment operands. Any predicate
involving an empty geometry returns false, including containment of an empty
geometry; recursively empty collections behave the same way.

Line boundaries follow the mod-two endpoint rule: a closed line has no boundary,
and a shared endpoint of an even number of multiline components is interior.
Collections combine their component sets; an interior component classification
takes precedence over a boundary classification. Disjoint polygon components
and their holes remain separate. Ring orientation does not change membership.

The managed implementation uses the published computational geometry techniques
of segment arrangements and vertical (trapezoidal) decomposition, with the
half-open ray crossing point-in-polygon algorithm. It independently implements
these techniques here; no external code or data is incorporated. Every binary64
ordinate is converted exactly to a reduced `BigInteger` rational. Segment
intersections, arrangement edge samples and face samples remain rational rather
than being rounded back to doubles. This avoids tolerances, arithmetic overflow,
underflow and missed narrow holes. Checking whole arrangement cells also detects
a line crossing a hole even when both endpoints are inside the shell, and a
polygon enclosing a hole even when its entire boundary lies in the other polygon.
The implementation favors exactness over the asymptotic efficiency of a sweep
line: segment intersections are enumerated pairwise.

After `LOAD spatial`, predicates can be used in `UPDATE` and `DELETE` filters,
`MERGE` conditions and `INSERT ... SELECT` queries. Exact evaluation observes
the statement's cancellation token.

SQL null operands return null. Nongeometry operands and calls with an argument
count other than two raise `FormatException`. Nonfinite XY coordinates are
rejected. The WKT/WKB/GeoJSON constructors validate geometry structure separately
from topology. Predicates do not repair topologically invalid rings or overlapping
polygon components: ray crossing interprets each shell with its listed holes,
and collection membership uses the component rules above. Results on such input
are deterministic set classifications under these rules, rather than a claim of
OGC validity. No topological equality or validity function is implied.

The binder returns null for unknown names so other binders can handle them.
[General predicate tests](../tests/ReactiveDB.Tests/GeometryPredicatesTests.cs)
cover crossing lines, closed and multipart paths, boundaries, holes, nested
collections, empty shapes and extreme finite coordinate scales.
