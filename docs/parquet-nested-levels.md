# Nested Parquet levels

The internal ParquetLevels decoder returns exactly the requested repetition and definition entries plus the byte offset of the value payload. V1 reads separate little-endian lengths; V2 uses explicit section lengths. Required dimensions consume no bytes. Continuation pages may begin with nonzero repetition.

Sections use the existing hybrid decoder. Final packed slots beyond the requested count are ignored, including arbitrary padding. Actual levels must not exceed their schema maxima. Counts are bounded to 16,777,216 and nesting maxima to 64.

Format reference: https://parquet.apache.org/docs/file-format/data-pages/encodings/
