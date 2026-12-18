# Explicit coordinate transformation

After [loading spatial](spatial-load-bindings.md), call `ST_Transform(geometry, source, target [, always_xy])`. Supported systems are `'EPSG:4326'` and `'EPSG:3857'`.

The default uses longitude X and latitude Y for geographic coordinates. Pass `false` for authority axis order, which uses latitude then longitude for EPSG:4326 and easting then northing for EPSG:3857. Nested geometry structure and Z and M values are preserved. SQL NULL propagates. Unsupported systems and invalid coordinates raise errors without clamping.
