# Parquet Brotli pages

The internal Brotli codec compresses a page as one Brotli stream. Decompression requires the exact uncompressed page length and allocates no larger output buffer. Incomplete or invalid streams, extra trailing bytes, concatenated streams, and mismatched lengths are rejected.
