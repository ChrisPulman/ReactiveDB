# Parquet output

Parquet.WriteAsync writes a PAR1 file to a writable stream without requiring seeking. Supply an ordered dictionary mapping column names to bool, int, long, float, double, string or byte[]. Every column is OPTIONAL; missing keys and null values produce null cells. Strings carry the UTF8 converted type annotation. Values must match the declared CLR type exactly.

The writer emits uncompressed v1 PLAIN data pages with hybrid definition levels in groups of at most 1024 rows. The return value is the number of rows. Empty sources still produce a schema and footer. Cancellation leaves partial output in the caller-owned stream. The writer retains row-group metadata until the footer is written; variable-size values can increase the memory required per group.

Wire metadata follows the Apache Parquet format thrift schema: https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift .

Select page compression with the overload accepting ParquetCompression.Uncompressed, Gzip, or Snappy before the cancellation token. Existing signatures retain uncompressed output. Snappy writes portable raw blocks with repeated-byte copies; gzip uses optimal compression. Page and column metadata record distinct compressed and uncompressed sizes.

## Typed and nested schemas

Parquet.WriteFieldsAsync takes an ordered list of ParquetField descriptions instead of a type dictionary. It supports every option of WriteAsync, and the same rows, compression, checksum and dictionary options. Fields are OPTIONAL unless AsRequired is called; a null in a required field or map key raises ArgumentException.

| Factory | Parquet output | Accepted values |
| --- | --- | --- |
| Scalar(name, type) | The same columns as WriteAsync | The exact CLR type |
| Decimal(name, precision, scale) | DECIMAL over INT32 (precision up to 9), INT64 (up to 18) or the smallest FIXED_LEN_BYTE_ARRAY (up to 38) | decimal or the engine's exact 38-digit SQL decimal |
| Timestamp(name, unit, isAdjustedToUtc) | INT64 TIMESTAMP in milliseconds, microseconds or nanoseconds | DateTime with Utc or Unspecified kind, DateTimeOffset or NanosecondTimestamp |
| Time(name, unit) | TIME over INT32 for milliseconds, otherwise INT64, with isAdjustedToUTC false | TimeOnly |
| List(name, element) | Three-level LIST: an optional group, a repeated group named list and an element | Any enumerable |
| Map(name, key, value) | Three-level MAP: an optional group, a repeated group named key_value, a required key and a value | Dictionaries or key-value pairs |
| Struct(name, children) | An optional group with one column per leaf | IReadOnlyDictionary<string, object?> keyed by child name |

Definition and repetition levels follow the [Dremel encoding](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#nested-types), so nulls are preserved at every nesting level and empty lists and maps remain empty. Decimal values must fit the declared precision and must not need rounding to the declared scale. Timestamps and times must be whole multiples of the column unit and fit INT64. Legacy TIMESTAMP_MILLIS and TIMESTAMP_MICROS converted types are written only for UTC timestamps, matching the format rules. A UTC column rejects DateTime values with Unspecified kind and a local column rejects Utc kind, so TIMESTAMP and TIMESTAMP WITH TIME ZONE remain distinct. Mismatched values raise ArgumentException before the footer is written.

Parquet.ReadAsync reads all of this back with the same schema: decimals as decimal or the exact SQL decimal, timestamps as DateTime or NanosecondTimestamp, TIME as TimeOnly, lists as immutable arrays, structs as dictionaries and maps as SQL maps. Tests rewrite the Apache nested_lists and nested_maps reference files and compare every row and leaf level. Parquet.Net 6.1 also reads the output.
