# Query file key/value metadata

`Parquet.QueryKeyValueMetadataAsync(stream, sql, cancellationToken)` and the
stream extension query `parquet_kv_metadata('input')` without decoding pages.
The caller retains ownership of the readable seekable stream.

The columns are `file_name` (string, always `input`), `key` (byte array), and
`value` (nullable byte array). Entries retain footer order and duplicate keys.
Missing values remain null; present empty values remain empty arrays. Binary
keys and values are preserved exactly.
The virtual `ordinal` column is a zero-based Int64 footer position, available
for explicit selection, filtering and ordering. `SELECT *` retains the three
standard columns.

```sql
SELECT file_name, value
FROM parquet_kv_metadata('input')
WHERE value IS NULL
ORDER BY 1
```

The regular mapped SQL engine supplies projection, predicates, ordinal ordering,
limits and aggregates. Only the supplied `input` source binds; filesystem paths
and quoted function text do not bind. Cancellation applies during footer reads
and row enumeration.
