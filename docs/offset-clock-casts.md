# Offset clock casts

Casting TIMETZ to TIME drops the offset and preserves the local wall clock and microseconds. Casting TIME to TIMETZ attaches the explicit deterministic offset UTC (+00:00). Neither conversion consults the host time zone.

Representable TIME values retain TimeOnly results. The SQL boundary 24:00:00 uses an internal boundary value, formats as 24:00:00 and compares after every TimeOnly value. A round trip preserves this boundary. Null inputs remain null; invalid conversions retain CAST and TRY_CAST failure semantics.
