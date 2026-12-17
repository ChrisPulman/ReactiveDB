# Logical column writing

Parquet.WriteAsync accepts DateOnly and all signed and unsigned 8, 16, 32 and 64 bit integers. Exact schema types are required. Missing or null values retain optional definition levels. Dates use signed days since 1970-01-01; unsigned 32 and 64 bit values preserve their bit patterns. Narrow integers use INT32 and 64 bit integers use INT64. DATE and narrow or unsigned integers carry compatible converted and logical annotations.
