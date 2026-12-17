# Compact metadata reader

ParquetCompact.Read consumes one bounded compact Thrift structure and advances the cursor beyond STOP. Positive field identifiers map to decoded CLR values. Maps are consumed as alternating key and value lists. Malformed, truncated, excessively nested and oversized inputs throw FormatException.

Integer values follow zigzag and unsigned varint encoding; floating point values are little endian. Binary data is copied into owned arrays.
