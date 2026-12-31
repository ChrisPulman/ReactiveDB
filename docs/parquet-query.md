# Querying Parquet streams

Call stream.QueryParquetAsync(sql, cancellationToken) with a readable, seekable caller-owned stream. Use SELECT expressions FROM read_parquet('input') or parquet_scan('input'). Filtering, aliases and aggregates use the SQL query engine, including null-safe comparisons such as `value IS NOT DISTINCT FROM NULL`. Footer metadata preserves columns for empty tables. The stream remains open; queries never open paths.

The [fixed Parquet limits](parquet-reader.md#limits) apply. To set lower limits for one query, pass [`ParquetReadLimits`](parquet-atomic-import.md#choosing-limits).
