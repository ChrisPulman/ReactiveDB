# Parquet writer compression

Pass ParquetCompression.Brotli or ParquetCompression.Lz4Raw to Parquet.WriteAsync to encode pages using standard codec identifiers 4 and 7. Lz4Raw uses raw blocks without a frame header. Existing schema, batching, and cancellation behavior applies.

The compression round-trip test enumerates all selectable codecs and checks both single-row and multi-page writes through the reader.
