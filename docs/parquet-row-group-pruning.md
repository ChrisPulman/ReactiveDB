# Integer row group pruning

`QueryParquetAsync` can skip column chunk reads for a simple query such as
`SELECT x FROM read_parquet('input') WHERE x = 42`.
The complete SQL predicate still filters decoded rows.

The initial optimization accepts a single bare column or `*` projection,
an unqualified equality predicate, and a signed integer literal. The column
must use unannotated INT32 or INT64 storage. An explicit type-defined column
order and modern minimum and maximum statistics with both exactness flags
set to true are required. Bounds must have the correct width and be ordered.
Other SQL forms, annotations, missing statistics, and invalid bounds use the
ordinary reader. Cancellation is checked before each group, including groups
whose data is skipped. Caller-owned streams remain open.

This conservative subset follows the [Parquet metadata specification](https://github.com/apache/parquet-format/blob/master/src/main/thrift/parquet.thrift)
for physical integer encoding, column orders and exact statistics.
