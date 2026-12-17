# Median absolute deviation

Use `mad(value)` to measure how far observations typically fall from the median. It takes the median of the absolute distances from the sample median. Null observations are skipped. An empty or all-null sample returns null. A singleton returns zero.

```sql
SELECT mad(reading) FROM (VALUES (1), (2), (3), (100)) t(reading);
-- 1

SELECT list_mad([DATE '2024-02-28', DATE '2024-03-01']);
-- 1 day
```

Decimal observations retain decimal arithmetic. Other numeric inputs return a double. The list form also accepts `list_aggregate(values, 'mad')`.

For `DATE`, `TIMESTAMP` and `TIME` inputs, the result is an `INTERVAL`. Dates represent midnight and can be combined with timestamps. Times compare by elapsed time from midnight and cannot be mixed with dates or timestamps. The result stores whole days and residual microseconds. Fractional microseconds are rounded to the nearest microsecond, with ties rounded up.

```sql
SELECT observed_at,
       mad(observed_at) OVER (
           ORDER BY observed_at ROWS BETWEEN 2 PRECEDING AND CURRENT ROW
       ) AS spread
FROM observations;
```
