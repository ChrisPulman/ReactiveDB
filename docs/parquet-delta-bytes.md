# Delta byte array pages

Physical pages support DELTA_LENGTH_BYTE_ARRAY for BYTE_ARRAY and DELTA_BYTE_ARRAY for BYTE_ARRAY and FIXED_LEN_BYTE_ARRAY. Prefixes refer to the preceding value within the page. Counts, suffix boundaries, reconstructed allocation limits, fixed widths, and trailing bytes are validated.

Wire semantics follow https://parquet.apache.org/docs/file-format/data-pages/encodings/.
