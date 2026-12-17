# Parquet byte stream split

The internal BYTE_STREAM_SPLIT codec encodes non-null INT32, INT64, FLOAT, DOUBLE, and FIXED_LEN_BYTE_ARRAY physical values. It transposes PLAIN value bytes into one consecutive stream per byte position. The caller supplies the physical type, number of values, and fixed array width where applicable; page framing, compression, and definition levels are separate concerns. Decoding requires the exact payload length and rejects truncated or trailing data.

The layout follows the [Parquet encoding specification](https://parquet.apache.org/docs/file-format/data-pages/encodings/).
