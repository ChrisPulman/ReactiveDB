# Parquet TIME writing

Declare `ParquetField.Time(name, unit)` and pass `TimeOnly` values to `WriteFieldsAsync`. Milliseconds use INT32; microseconds and nanoseconds use INT64. Null values remain null. The modern TIME annotation records local time (`isAdjustedToUTC=false`). Milliseconds and microseconds also carry the matching legacy converted annotation for interoperable readers. Nanoseconds have no legacy converted annotation.

Values must be exactly representable in the declared unit: finer fractional values throw `ArgumentException` rather than being rounded. Reading the output restores `TimeOnly` values.
