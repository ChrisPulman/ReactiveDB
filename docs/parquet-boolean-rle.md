# Boolean RLE pages

The reader accepts length-prefixed hybrid RLE boolean values in data pages V1 and V2, including optional values and nulls. Flat V2 pages can carry an explicit zero-width repetition stream. Both level and value streams retain exact length and run validation.

Wire framing follows the [Parquet encoding specification](https://github.com/apache/parquet-format/blob/master/Encodings.md#run-length-encoding--bit-packing-hybrid-rle--3).
