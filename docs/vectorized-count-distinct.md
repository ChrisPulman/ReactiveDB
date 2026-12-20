# Integral and text distinct counts in vector batches

```sql
SELECT device_id, count(DISTINCT reading_id) AS readings,
       avg(temperature) AS mean_temperature
FROM telemetry
WHERE reading_id IS NOT NULL
GROUP BY device_id;
```

COUNT(DISTINCT column) supports vector batches for INTEGER, BIGINT, VARCHAR and TEXT with supported filters, and nullable integral grouping keys. Nulls are ignored and duplicate values count once across batches. Empty inputs return long zero. Cancellation is checked during scans and insertion chunks. Text sets compare exact strings ordinally. Explicit collation expressions and other DISTINCT argument types retain row execution.

Each execution owns its sets. The grouping key and input slot identify a set, so a null key stays distinct from zero. The same column can feed multiple aggregates. A group with only null arguments still appears with count zero.

Memory grows with the number of unique non-null values per group. Repeated readings reuse entries. For a fixed set of keys and values, increasing the batch count does not require retaining the previous batches.
