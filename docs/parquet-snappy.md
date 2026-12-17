# Raw Snappy decoding

The internal `ParquetSnappy.Decompress(byte[], int maximumOutputLength)` helper decodes the raw block format used for compressed Parquet page payloads. It supports all literal length encodings, one-, two- and four-byte copy offsets, and overlapping copies. The caller supplies a maximum decoded byte count; headers exceeding this bound fail before output allocation.

Null input and negative bounds throw argument exceptions. Truncated headers or tags, invalid offsets, output overruns, trailing elements, and a decoded size differing from the header throw `FormatException`. Empty output is encoded by a zero length header. Framed streams, page headers and SQL reader integration are outside this helper.

Reference: [raw Snappy format](https://github.com/google/snappy/blob/main/format_description.txt). TUnit byte fixtures exercise all tag types and bounded malformed input. `ParquetSnappyBenchmarks.Decode` materializes the returned block.
