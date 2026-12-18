# GeoJSON geometry conversions

After [loading spatial](spatial-load-bindings.md), use `ST_AsGeoJSON(geometry)` to serialize a geometry fragment and `ST_GeomFromGeoJSON(text)` to read one. Both functions evaluate their operand per row and preserve SQL NULL. Invalid operand types and malformed fragments raise a format error.

The [GeoJSON codec](geometry-geojson-codec.md) defines the supported geometry shapes and precision.
