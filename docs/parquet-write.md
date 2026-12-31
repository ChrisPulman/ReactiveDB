# Parquet output

`Parquet.WriteAsync` writes to a writable stream without requiring seeking. Supply an ordered dictionary mapping column names to Boolean, signed or unsigned 8–64-bit integers, `float`, `double`, `string`, `byte[]`, `DateOnly` or `Guid`. The type-dictionary overloads declare optional fields. Missing keys and null values produce null cells. Strings carry the UTF8 converted type annotation. Values must match the declared CLR type exactly.

By default the writer emits uncompressed v1 PLAIN data pages with hybrid definition levels and a target of 1,024 rows per group. The return value is the number of rows. Empty sources still produce a schema and footer. Cancellation or an error leaves partial output in the caller-owned stream. `ExportAsync`, `COPY TO` and `EXPORT DATABASE` publish a file only after it is complete. The writer retains row-group metadata until the footer is written.

## Page and group sizes

Every file stays within the [limits of the reader](parquet-reader.md#limits). This applies to all codecs, dictionaries, encrypted files and nested columns.

| Unit | Rule |
| --- | --- |
| Data page | A new page starts at the next row when the page would exceed about 8 MiB. If one row of a list or map column is longer, it continues on a new page at about 32 MiB. |
| Single value | A value of more than 8 MiB can fill a page alone, up to 64 MiB including levels and the length prefix. |
| Dictionary | A column chunk with more than 32 MiB of distinct strings uses plain pages. |
| Row group | A group ends after the selected row count, or earlier when it holds about 64 MiB of values and levels. A larger row gets its own group. |

Tables with short values are not affected: 1,024 rows still give one group and one page for each column. The buffered values of one group are bounded by the group size or by one row, whichever is larger.

The writer reports data that cannot fit:

| Data | Error |
| --- | --- |
| A value whose stored or decompressed page would exceed 64 MiB | `ArgumentException` with the column and the limit |
| A row with more than 16,777,216 values, or more than 256 MiB of stored pages, in one column | `ArgumentException` with the column and the limit |
| A schema of more than 65,536 elements or 64 levels with the root, or a field name of more than 1 MiB | `ArgumentException` before the first byte |
| A footer of more than 64 MiB, or more than 1,048,576 row groups | `InvalidOperationException` during the export |

Wire metadata follows the Apache Parquet format thrift schema: https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift .

Select page compression through a compression overload or `ParquetWriteOptions`. Available codecs are Uncompressed, Snappy, Gzip, Brotli, Zstandard and Lz4Raw. Page and column metadata record distinct compressed and uncompressed sizes.

`ParquetWriteOptions.PageSize` selects the estimated byte target from 1 through 33,554,432; its default is 8,388,608. This is a target rather than a hard limit: pages normally end at row boundaries and oversized rows or values retain the limits above. `PageVersion` accepts 1 (the stable default) or 2. Version 2 pages always begin at a row boundary and never split a repeated row. A complete row can exceed the soft target; a row exceeding the hard page limit fails explicitly with `ArgumentException`. Version 2 pages store repetition and definition sections uncompressed and apply the selected codec only to values. Checksums cover the complete stored body for either version.

`CompressionLevel` is an optional integer: Gzip accepts 0–9, Brotli 0–11 and Zstandard 1–22. Null preserves the existing codec default. Uncompressed, Snappy and Lz4Raw reject an explicit level. Invalid page targets, versions or codec and level combinations fail before row enumeration or the first output byte.

`COPY ... TO ... (FORMAT parquet, COMPRESSION gzip, COMPRESSION_LEVEL 9, PAGE_SIZE 1048576, PAGE_VERSION 2)` exposes the same controls. The three added options require Parquet and are validated before destination publication.

## Typed and nested schemas

Parquet.WriteFieldsAsync takes an ordered list of ParquetField descriptions instead of a type dictionary. It supports every option of WriteAsync, and the same rows, compression, checksum and dictionary options. Fields are OPTIONAL unless AsRequired is called; a null in a required field or map key raises ArgumentException.

| Factory | Parquet output | Accepted values |
| --- | --- | --- |
| Scalar(name, type) | The same columns as WriteAsync | The exact CLR type |
| Decimal(name, precision, scale) | DECIMAL over INT32 (precision up to 9), INT64 (up to 18) or the smallest FIXED_LEN_BYTE_ARRAY (up to 38) | decimal or `ExactDecimal` |
| Timestamp(name, unit, isAdjustedToUtc) | INT64 TIMESTAMP in milliseconds, microseconds or nanoseconds | DateTime with Utc or Unspecified kind, DateTimeOffset or NanosecondTimestamp |
| Time(name, unit) | TIME over INT32 for milliseconds, otherwise INT64, with isAdjustedToUTC false | TimeOnly |
| List(name, element) | Three-level LIST: an optional group, a repeated group named list and an element | Any enumerable |
| Map(name, key, value) | Three-level MAP: an optional group, a repeated group named key_value, a required key and a value | Dictionaries or key-value pairs |
| Struct(name, children) | An optional group with one column per leaf | IReadOnlyDictionary<string, object?> keyed by child name |

Definition and repetition levels follow the [Dremel encoding](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#nested-types), so nulls are preserved at every nesting level and empty lists and maps remain empty. Decimal values must fit the declared precision and must not need rounding to the declared scale. Timestamps and times must be whole multiples of the column unit and fit INT64. Legacy TIMESTAMP_MILLIS and TIMESTAMP_MICROS converted types are written only for UTC timestamps, matching the format rules. A UTC column rejects DateTime values with Unspecified kind and a local column rejects Utc kind, so TIMESTAMP and TIMESTAMP WITH TIME ZONE remain distinct. Mismatched values raise ArgumentException before the footer is written.

Parquet.ReadAsync reads all of this back with the same schema: decimals as decimal or `ExactDecimal`, timestamps as DateTime or NanosecondTimestamp, TIME as TimeOnly, lists as immutable arrays, structs as dictionaries and maps as SQL maps. Tests rewrite the Apache nested_lists and nested_maps reference files and compare every row and leaf level. Parquet.Net 6.1 also reads the output.
