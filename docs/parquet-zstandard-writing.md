# Zstandard Parquet writing

Select `ParquetCompression.Zstandard` when calling `Parquet.WriteAsync` to encode data and dictionary pages as Zstandard frames. The writer records Parquet codec 6. The writer [divides larger columns into pages](parquet-write.md#page-and-group-sizes). A single value that needs a page of more than 64 MiB raises `ArgumentException` with the column and the limit, as with every other codec.

Each export owns a compressor and reuses one pooled scratch buffer across pages. The writer clears the buffer before returning it to the pool on growth, completion, cancellation or failure. Each page remains an independent frame.
