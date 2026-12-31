# Explicit coordinate transformation

After [loading spatial](spatial-load-bindings.md), call `ST_Transform(geometry, source, target [, always_xy])`. The version 1 managed CRS catalog supports the following WGS 84 systems:

| Identifier | System | Conversion |
| --- | --- | --- |
| `EPSG:4326` | Geographic, degrees | WGS 84 longitude and latitude |
| `EPSG:3857` | Web Mercator, metres | Spherical Mercator |
| `EPSG:3395` | World Mercator, metres | Ellipsoidal Mercator variant A, [EPSG method 9804](https://epsg.io/9804-method) |
| `EPSG:32601`–`EPSG:32660` | UTM north, metres | Fourth-order Krüger Transverse Mercator, [EPSG method 9807](https://epsg.io/9807-method) |
| `EPSG:32701`–`EPSG:32760` | UTM south, metres | Same method with the southern false northing |

The default uses longitude X and latitude Y for EPSG:4326. Pass `false` for authority axis order, which puts latitude first in EPSG:4326. Projected systems always use easting then northing. Nested geometry structure and Z and M values are preserved. Only existing vertices are transformed. SQL NULL propagates.

UTM conversions accept longitude within three degrees of the selected zone's central meridian and latitude from 0° to 84° north or 80° south to the equator. Zone selection is explicit. The implementation uses the published WGS 84 ellipsoid and UTM offsets and scale factor. The truncated Krüger series applies only inside the stated domain, with a small floating-point margin at its edges.

Unknown identifiers, coordinates outside the supported domain, and datum or grid transformations raise an error. The catalog has no grid dependencies or approximate datum fallback.
