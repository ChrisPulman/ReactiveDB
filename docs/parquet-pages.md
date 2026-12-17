# Physical column pages

ParquetPages decodes flat required and optional column chunks, data pages v1/v2 and PLAIN dictionaries. Physical values are returned without logical conversion. Page and column lengths are bounded and cancellation is checked between pages.

The decoder accepts uncompressed, Snappy and Gzip payloads. If the page header contains a CRC32, the decoder verifies it against the stored body before decompressing it. Integer columns support DELTA_BINARY_PACKED, and supported fixed-width columns accept BYTE_STREAM_SPLIT. Corrupt checksums, mismatched delta counts and trailing delta bytes raise `FormatException`.
