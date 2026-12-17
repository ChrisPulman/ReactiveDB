# Parquet stream reader

`Parquet.ReadAsync(Stream, CancellationToken)` enumerates flat required and optional columns in row group order. The stream must support reading and seeking; argument validation happens when the method is called. Reading starts at the file header, changes the stream position, and leaves the caller's stream open.

Supported physical values are Boolean, INT32, INT64, FLOAT, DOUBLE, BYTE_ARRAY and FIXED_LEN_BYTE_ARRAY. Binary values remain byte arrays. UTF8/string annotations produce strict UTF8 strings; signed 32-bit and 64-bit integer annotations retain their physical CLR values. Unsupported logical types, nested columns and references to external column files raise `FormatException`.

The reader delegates page decoding to the portable page decoder, including uncompressed and Snappy column chunks. It validates footer and chunk boundaries before allocating their buffers. Limits are 64 MiB per metadata footer, 256 MiB per compressed column chunk, 16,777,216 rows per group, and 65,536 schema elements including the root. One row group's decoded columns are retained while its rows are enumerated.

Cancellation is checked during file IO, group decoding and row enumeration. Early disposal stops enumeration without closing the stream. The stream must remain available and must not be accessed concurrently while reading.

Tests include independent compact metadata and required-page wire fixtures, malformed lengths and offsets, duplicate columns, unsupported schemas and annotations, every supported physical type, null rows, and writer roundtrips. Framing follows the [Parquet file format](https://parquet.apache.org/docs/file-format/).

Integer annotations support signed and unsigned 8, 16, 32 and 64 bit widths, including legacy converted annotations and matching paired annotations. Narrow integer ranges and physical storage types are validated. Unsigned 32 and 64 bit values preserve their high bits; null values remain null. Conflicting paired integer annotations are rejected.
