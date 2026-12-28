# Delta binary packed integers

The internal ParquetDeltaBinary codec encodes signed INT32 and INT64 sequences using 128-value blocks and four 32-value miniblocks. Arithmetic wraps at the physical integer width. Partial miniblocks are padded, while unused miniblocks have zero width.

Decode validates block dimensions, bit widths, variable integers, and truncated input before reading. Before allocating the value array, decoding also checks that the remaining input can contain the minimum delta and width headers for every declared block. The maximumCount parameter bounds allocations; the default is one million values. The consumed output marks the next encoding in a concatenated stream.

Format reference: https://github.com/apache/parquet-format/blob/master/Encodings.md#delta-encoding-delta_binary_packed--5
