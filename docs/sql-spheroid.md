# Point spheroid measurements

After [loading spatial](spatial-load-bindings.md), supply point coordinates in degrees with longitude X and latitude Y.

- `ST_Distance_Spheroid(point, point [, ellipsoid])` returns metres or NULL for an empty point.
- `ST_DWithin_Spheroid(point, point, threshold [, ellipsoid])` checks proximity in metres. An empty point returns false. The threshold must be finite and nonnegative.

The default ellipsoid is `'WGS84'`. You can also pass `'GRS80'`. SQL NULL propagates.
