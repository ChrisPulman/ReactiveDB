# Parquet stream reader

`Parquet.ReadAsync(Stream, CancellationToken)` enumerates rows in row-group order, including required and optional fields, nested structs, lists and maps. The stream must support reading and seeking. Argument validation happens when the method is called. Reading starts at the file header, changes the stream position and leaves the caller's stream open.

Supported physical types include BOOLEAN, INT32, INT64, INT96, FLOAT, DOUBLE, BYTE_ARRAY and FIXED_LEN_BYTE_ARRAY. Unannotated binary values remain byte arrays. String annotations produce strict UTF-8 strings. See the [value mapping inventory](ColumnarFormatInventory.md#section-contracts) for integer, decimal, temporal, UUID and nested mappings. Recognized future logical tags may fall back to their physical values. External column-file references are rejected.

The managed page decoder supports uncompressed, Snappy, Gzip, Brotli, Zstandard, LZ4_RAW and legacy framed LZ4 chunks. It validates footer and chunk boundaries before allocating their buffers. See [limits](#limits) for the fixed bounds. One row group's decoded columns are retained while its rows are enumerated.

Cancellation is checked during file IO, group decoding and row enumeration. Early disposal stops enumeration without closing the stream. The stream must remain available and must not be accessed concurrently while reading.

Tests include independent compact metadata and required-page wire fixtures, malformed lengths and offsets, duplicate columns, unsupported schemas and annotations, every supported physical type, null rows, and writer roundtrips. Framing follows the [Parquet file format](https://parquet.apache.org/docs/file-format/).

## Limits

These bounds are fixed. They apply to every reader: `Parquet.ReadAsync`, `QueryParquetAsync`, `read_parquet`, `COPY FROM` and `IMPORT DATABASE`. A file outside them raises `FormatException`. Encrypted files report an authentication or format error instead.

| Item | Limit |
| --- | --- |
| Footer | 64 MiB |
| Schema elements, including the root | 65,536 |
| Nested schema path | 64 levels, including the root |
| Metadata list entries, such as row groups, and one metadata text or binary value | 1,048,576 entries or bytes |
| Rows in one row group, and values in one column chunk | 16,777,216 |
| Stored bytes of one column chunk | 256 MiB |
| One page, both stored and decompressed | 64 MiB |
| One encrypted module | 64 MiB |
| Bloom filter of one column chunk | 128 MiB |
| `DECIMAL` precision that can be written | 38 digits |
| Row-group pruning | A filter of more than 128 tokens reads every row group. The result is the same. |

There is no fixed limit for the file length or the total row count. Set [`ParquetReadLimits`](parquet-atomic-import.md#choosing-limits) for files that you do not trust.

**Wide values.** The ReactiveDB writer [divides pages and row groups by size](parquet-write.md#page-and-group-sizes), so ReactiveDB can read every file that it writes. A single text or binary value of about 64 MiB or more does not fit in a page, and the export fails with the name of the column. For such values, use the CSV or JSON format, or a [database backup](snapshot-backup.md). The limits stay fixed because they protect against harmful files. A file from another program can still exceed them.

Integer annotations support signed and unsigned 8, 16, 32 and 64 bit widths, including legacy converted annotations and matching paired annotations. Narrow integer ranges and physical storage types are validated. Unsigned 32 and 64 bit values preserve their high bits; null values remain null. Conflicting paired integer annotations are rejected.
