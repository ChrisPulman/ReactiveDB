# SQL logical type descriptors

`SqlLogicalType.Parse(declaration)` validates a complete type declaration and returns an immutable value. `Name` and `ToString()` return its canonical declaration; equality and hashing use that declaration.

Scalar aliases normalize to canonical names. Decimal declarations retain precision and scale (default `DECIMAL(18,3)`, or scale zero with precision alone). Precision is between 1 and 38 and scale cannot exceed precision.

Recursive declarations support `STRUCT(name TYPE, ...)`, `UNION(tag TYPE, ...)`, `MAP(KEY, VALUE)`, `TUPLE(TYPE, ...)`, `LIST(TYPE)`, `TYPE[]`, and positive fixed lengths `TYPE[N]`. Canonical field names are double quoted with doubled embedded quotes. Field names retain their spelling and must be unique without regard to case.

`BaseName`, `Children`, `FieldNames`, `Precision`, `Scale`, `ArrayLength` and `TemporalUnit` expose structural metadata without reflection. Temporal units distinguish seconds, milliseconds, microseconds and nanoseconds. Descriptors do not add SQL functions or execute conversions.

Malformed declarations throw `FormatException`; null input throws `ArgumentNullException`. Recursive nesting is limited to 128 levels.
