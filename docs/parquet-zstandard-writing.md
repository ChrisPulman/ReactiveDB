# Zstandard Parquet writing

Select `ParquetCompression.Zstandard` when calling `Parquet.WriteAsync` to encode data and dictionary pages as Zstandard frames. The writer records Parquet codec 6. Individual uncompressed pages are limited to 64 MiB.

Each export owns a compressor and reuses one pooled scratch buffer across pages. The writer clears the buffer before returning it to the pool on growth, completion, cancellation or failure. Each page remains an independent frame.
