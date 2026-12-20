# Parquet row groups

Set ParquetWriteOptions.RowGroupSize to a positive row count (default 1024).
The writer flushes each complete group before requesting the next input row and flushes the final partial group before its footer. Flat and nested schemas share the same setting. Page compression, checksums and dictionaries apply independently to each group. Empty input emits a valid file with no groups.

Only current group values are buffered. Footer metadata grows with the number of groups; individual variable length values are not byte limited. The caller owns the output stream. Invalid sizes fail before input enumeration or output writes.
