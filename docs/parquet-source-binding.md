# Caller stream SQL sources

`QueryParquetAsync` binds `read_parquet('input')` and `parquet_scan('input')`
to the same caller-owned stream. Both spellings can occur in one `UNION ALL`
query, including different casing. Common table expressions and derived tables
can wrap these calls.

Only calls in source positions bind the stream. Comments, string literals,
quoted identifiers and scalar calls cannot introduce a stream source. Unrelated
physical table names are rejected. SQL line comments and nested block comments
are removed before binding.

`parquet_metadata('input')` and `parquet_file_metadata('input')` select their
respective metadata layouts. A query cannot combine different metadata layouts
or combine metadata and data scans. SQL joins retain the limitations of stream
queries. The caller retains ownership of the stream and cancellation continues
to apply during enumeration. `current_query()` observes the bound query text,
as it does for existing stream queries.
