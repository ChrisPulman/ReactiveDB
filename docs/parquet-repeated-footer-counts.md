# Repeated schema footer counts

The pinned `repeated_no_annotation.parquet` fixture has a contradictory footer.
Independent inspection of its compact protocol bytes finds file field 3 encoded
as `16 00` (zero rows), but the only row group has field 3 encoded as `16 0C`
(six rows). Its three physical leaves agree with its three column chunks.
The rejection `Invalid row group counts` therefore protects the required file
row total; repeated fields do not make a nonempty row group compatible with a
zero file total.

Generated independent compact fixtures exercise this contradiction and a matching
six-row total with the same repeated schema. No page decoding is required.

The format definition specifies file `num_rows` as the number of rows in the file
and row-group `num_rows` as the number of rows in that group:
https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift
