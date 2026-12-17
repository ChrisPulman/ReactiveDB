# Parquet DATE input

`Parquet.ReadAsync` returns `DateOnly` for flat INT32 columns annotated with DATE, using either the logical annotation, the legacy converted annotation, or matching annotations together. Values are signed days since 1970-01-01. Optional null values remain null.

The reader rejects incompatible physical types, conflicting annotations, nonempty or malformed logical DATE structures, and values outside 0001-01-01 through 9999-12-31 with `FormatException`. An unannotated INT32 remains an integer. DATE writing is not provided by this change.

The independent fixtures exercise pre-epoch values, the epoch, a Gregorian leap day, both calendar endpoints, nulls, and malformed metadata. `ParquetDateBenchmarks` enumerates and materializes every DATE value before returning a checksum.

Reference: [Parquet logical DATE specification](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#date).
