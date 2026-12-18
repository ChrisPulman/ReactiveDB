# Spatial interchange checks

The spatial round-trip tests pass WKT geometries through GeoJSON and back through WKT, checking canonical output and serialized coordinates for nested collections, multipolygons with holes, three-dimensional positions, and finite floating-point extremes. A translated grid independently checks polygon containment and intersection, including exterior and hole boundaries, after interchange.

The polygon and collection structures follow [RFC 7946 sections 3.1.6–3.1.8](https://www.rfc-editor.org/rfc/rfc7946#section-3.1.6). These checks cover planar geometry behavior; they do not assert geographic projection or geodesic calculations.
