# Managed planar measurements

`GeometryMeasurements` supplies internal `Area`, `Length`, and `Perimeter` methods for managed simple features. Each requires an explicit cancellation token. Measurements use X and Y in coordinate units, without projection or geodesic interpretation; Z and M do not contribute.

Area sums polygon shells minus holes regardless of ring orientation. Length sums line components only. Perimeter sums polygon ring boundaries, including holes. Multi geometries and mixed collections aggregate the corresponding components. Empty shapes and point components contribute zero.

Area translates each ring to its first vertex, scales the two axes by powers of two independently, and compensates determinant products and accumulation. This avoids cancellation from large coordinate offsets and avoids overflowing intermediate products for representable areas. Length uses a scaled hypotenuse. Nonfinite planar coordinates and unknown kinds are rejected; an unrepresentable finite result raises `OverflowException`. Null geometry arguments and null components are rejected. Cancellation is checked during component and vertex traversal.

The differential numeric suite compares many-vertex translated polygons against independent decimal shoelace arithmetic and compares rectangles with analytic width-times-height and boundary formulas, including reversed rings, trillion-unit translations, and large finite magnitudes. It also checks holes, mixed collections, every empty kind, degenerate rings, overflow, invalid coordinates, and cancellation. This is an internal arithmetic foundation; SQL binding is separate work.
