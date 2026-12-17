# Compressed page reading

Parquet readers accept BROTLI (4) and LZ4_RAW (7) for dictionary and data pages. V2 definition levels remain uncompressed. Page CRC validation precedes decompression, and corrupt compressed payloads surface as FormatException. Legacy LZ4 (5) and ZSTD (6) remain unsupported.

Wire fixtures independently encode the integer 42 in a raw LZ4 literal block and an uncompressed Brotli meta block. The benchmark materializes decoded page values.

Format reference: https://parquet.apache.org/docs/file-format/data-pages/compression/
