# Parquet hybrid codec

The internal ParquetRle codec encodes and decodes unsigned levels and dictionary indices at widths 0 through 32. Repeated runs of at least eight values use RLE; other values use groups of eight packed least significant bit first, with final padding. Optional four byte little endian framing supports version 1 level streams. Version 2 levels and dictionary index bodies omit framing; callers supply dictionary bit width separately from its one byte page header.

Decoding requires the expected value count and rejects truncated, overflowing, empty, oversized and trailing runs. When the count exceeds eight values per encoded byte, the decoder checks the run headers and payload lengths before allocating the output array. Final packed padding is ignored.

Format reference: https://parquet.apache.org/docs/file-format/data-pages/encodings/
