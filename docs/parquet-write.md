# Parquet output

Parquet.WriteAsync writes a PAR1 file to a writable stream without requiring seeking. Supply an ordered dictionary mapping column names to bool, int, long, float, double, string or byte[]. Every column is OPTIONAL; missing keys and null values produce null cells. Strings carry the UTF8 converted type annotation. Values must match the declared CLR type exactly.

The writer emits uncompressed v1 PLAIN data pages with hybrid definition levels in groups of at most 1024 rows. The return value is the number of rows. Empty sources still produce a schema and footer. Cancellation leaves partial output in the caller-owned stream. The writer retains row-group metadata until the footer is written; variable-size values can increase the memory required per group.

Wire metadata follows the Apache Parquet format thrift schema: https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift .

Select page compression with the overload accepting ParquetCompression.Uncompressed, Gzip, or Snappy before the cancellation token. Existing signatures retain uncompressed output. Snappy writes portable raw blocks with repeated-byte copies; gzip uses optimal compression. Page and column metadata record distinct compressed and uncompressed sizes.
