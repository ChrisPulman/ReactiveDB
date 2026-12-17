# Parquet column metadata

Call Parquet.ReadColumnMetadataAsync(stream, cancellationToken) to inspect footer column chunks in row group order. Each result exposes the schema path, compression codec identifier, compressed and uncompressed sizes, number of values, data and optional dictionary page offsets, and encoding identifiers. The readable seekable caller-owned stream remains open. Data pages are never decoded.

Malformed counts, negative sizes, invalid offsets, and external column files raise FormatException. Cancellation is observed during footer reads and row group traversal.
