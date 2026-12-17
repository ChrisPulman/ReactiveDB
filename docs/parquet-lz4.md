# Raw LZ4 blocks

ParquetLz4 implements codec 7 raw blocks with exact decoded length bounds, overlapping matches, and rejection of truncated lengths, invalid offsets and output overflow. Compression emits distance-one runs and preserves the required final five literals and twelve-byte match-start margin. Other data uses literal sequences. No frame header or size prefix is emitted.
