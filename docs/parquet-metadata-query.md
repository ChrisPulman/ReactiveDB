# Query Parquet metadata

QueryParquetAsync accepts parquet_file_metadata('input') and parquet_metadata('input'). Only the caller-owned readable seekable stream is used. It remains open; paths and glob patterns are rejected. To describe local files by path, use the [file query API](SqlFileQueries.md#parquet-metadata).

File rows expose file_name, created_by, num_rows, num_row_groups, format_version and num_columns. Counts and identifiers use Int64. Column rows expose file_name, row_group_id, path_in_schema, compression (numeric codec identifier), num_values, data_page_offset, nullable dictionary_page_offset, total_compressed_size and total_uncompressed_size. These columns reflect the existing typed metadata API; pages are not decoded.

SELECT projections, filters and COUNT(*) use the regular SQL evaluator. Cancellation is propagated to footer reading and query evaluation.

A statement may repeat the same source function with different casing. Mixing source functions in a single statement raises FormatException.

```sql
SELECT path_in_schema, num_values
FROM parquet_metadata('input')
WHERE row_group_id = 0;
```
