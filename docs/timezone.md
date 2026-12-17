# Time zone conversions

`timezone(zone, timestamp)` interprets a `DateTime` wall clock in the named zone and returns a UTC `DateTimeOffset` instant. `timezone(zone, instant)` renders a `DateTimeOffset` as a local `DateTime` with unspecified kind. Nest these calls to convert between named zones.

Named zones use the operating system time zone database, including seasonal offsets and fractional-hour regions. Ambiguous and skipped local times use the standard offset. Null arguments produce null; invalid names, numeric offsets, unsupported values and incorrect arity produce `FormatException`.
