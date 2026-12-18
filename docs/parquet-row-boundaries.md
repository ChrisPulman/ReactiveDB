# Nested leaf row boundaries

ParquetRowBoundaries.Create indexes complete leaf repetition and definition vectors concatenated across pages. Each repetition zero starts a logical row. Null and empty markers remain entries, preserving their definition levels and distinct positions. The final offset is the full entry count.

Schema thresholds identify each repeated ancestor's definition level. Continuations require both adjacent entries to define that ancestor. Validation precedes offset allocation, and declared rows cannot exceed entries. Cancellation is checked throughout traversal.

Encoding reference: https://parquet.apache.org/docs/file-format/nestedencoding/
