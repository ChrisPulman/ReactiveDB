# Query nested Parquet streams

`Parquet.QueryParquetAsync` accepts `read_parquet('input')` and its alias
`parquet_scan('input')` for caller-owned seekable streams. Nested fields bind
as top-level columns: selecting a struct returns its dictionary value and
selecting a collection returns its assembled collection value. Descendant
physical leaf names are not independent SQL columns.

Bindings come from the schema even when the file contains no rows. Filters,
projection and aggregates use the assembled rows. Flat row-group statistics
pruning is disabled for nested schemas. Cancellation flows through planning,
decoding and query evaluation.
