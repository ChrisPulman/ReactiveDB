# Wide timestamps

Modern TIMESTAMP annotations accept twelve-byte fixed arrays containing signed two's-complement little-endian unit counts since the Unix epoch. Conversion uses Int128 nanoseconds before checking the CLR calendar range. UTC-adjusted values produce UTC DateTime values; local values produce Unspecified values. Values outside the CLR calendar or with fractional ticks return NanosecondTimestamp, preserving the exact unit count and UTC adjustment flag for both INT64 and wide carriers. Deprecated INT96 remains a separate representation. Legacy timestamp annotations continue to require INT64.

Reference: https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#timestamp
