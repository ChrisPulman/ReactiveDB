# Managed binary geometry

The internal `WkbGeometry` codec reads and writes ISO simple feature WKB with either byte order, types 1–7, and dimensional offsets 0, 1000, 2000 and 3000. Empty points use NaN ordinates; other empty shapes use zero counts.

Inputs and outputs are bounded to 16 MiB and 64 nested collection levels. Truncation, trailing bytes, unsupported type flags, nonfinite coordinates, invalid path lengths, unclosed rings, and mismatched component types or dimensions are rejected. Cancellation is checked while traversing coordinates and collections. The writer validates the completed binary representation before returning it.

This codec is an internal building block; it does not introduce SQL functions. SRID-bearing extensions are unsupported.

References: [OGC Simple Feature Access](https://portal.ogc.org/files/?artifact_id=25355) and [ISO WKB layout](https://libgeos.org/specifications/wkb/).
