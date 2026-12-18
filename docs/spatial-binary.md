# Binary geometry functions

These internal expression adapters require separate registration with the loaded spatial extension. The reader consumes a span of input bytes synchronously and retains only the parsed geometry.

`ST_GeomFromWKB(blob)` parses a binary value into a geometry. `ST_AsWKB(geometry)` and its alias `ST_AsBinary(geometry)` return a binary value in little-endian WKB. Each function takes one argument and propagates null. Invalid values and malformed binary data raise a format error.

The managed codec supports point, line string, polygon, multi-point, multi-line string, multi-polygon and geometry collection with XY, XYZ, XYM and XYZM coordinates. Both byte orders are accepted on input. The limits and validation rules are described in [Managed binary geometry](wkb-geometry.md). SRID-bearing extensions are not supported.

For example, `POINT (1 2)` encodes as `0101000000000000000000F03F0000000000000040`.
