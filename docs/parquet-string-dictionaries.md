# String dictionary encoding on Parquet writes

Pass true for dictionaryEncoding to the WriteAsync overload that also accepts compression and writePageChecksums. Existing overloads retain plain encoding.

Each bounded row group independently dictionaries repeated nonnull strings using ordinal equality. Unique values and all-null columns retain plain encoding. Dictionary pages use PLAIN values (encoding 0), followed by data pages using RLE_DICTIONARY (encoding 8). Definition levels preserve null positions. Each dictionary and data page independently uses the chosen codec and optional stored-body checksum.

The encoding follows the [Parquet encoding specification](https://parquet.apache.org/docs/file-format/data-pages/encodings/).
