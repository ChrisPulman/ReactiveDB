# Parquet row groups

Set `ParquetWriteOptions.RowGroupSize` to a row count between 1 and 16,777,216. The default is 1,024.
A group ends earlier when it holds about [64 MiB of values and levels](parquet-write.md#page-and-group-sizes).
The writer flushes each complete group before requesting the next input row and flushes the final partial group before its footer. Flat and nested schemas share the same setting. Page compression, checksums and dictionaries apply independently to each group. Empty input emits a valid file with no groups.

Only current group values are buffered. Footer metadata grows with the number of groups. The writer divides wide columns into several pages. A single value must fit in one page of [64 MiB](parquet-reader.md#limits). The caller owns the output stream. Invalid sizes fail before input enumeration or output writes.

Start with the default of 1,024 rows. In a short in-process .NET 10 Windows x64 run of `ParquetRowGroupBenchmarks`, writing 4,096 integer and time pairs to `Stream.Null` allocated 495 KiB at 256 rows per group, 452 KiB at 1,024 and 622 KiB at 4,096. Repeat with representative columns and the intended storage device before tuning.
