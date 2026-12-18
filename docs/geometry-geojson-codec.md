# Geometry GeoJSON codec

The internal GeometryGeoJsonCodec reads geometry objects with a bounded UTF-8 reader and writes them without reflection. It supports the seven geometry families, polygon interior rings, empty coordinate arrays and XY/XYZ positions. Measured positions are rejected because RFC 7946 defines no measure ordinate. Features are outside this geometry-only API.

Input is limited to 16 MiB and 64 JSON levels. Operations accept explicit cancellation tokens. Coordinates must be finite and dimensionally consistent. Polygon rings must close and contain at least four positions. Foreign object members are ignored.

Reference: https://www.rfc-editor.org/rfc/rfc7946 sections 3.1.1–3.1.8.
