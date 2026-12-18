# Zstandard Parquet writing

Select `ParquetCompression.Zstandard` when calling `Parquet.WriteAsync` to encode data and dictionary pages as Zstandard frames. The writer records Parquet codec 6. Individual uncompressed pages are limited to 64 MiB.
