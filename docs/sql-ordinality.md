# Series source positions

Append WITH ORDINALITY to range or generate_series to expose a BIGINT ordinality column starting at one. Positions belong to the unfiltered source; WHERE, ORDER BY and LIMIT preserve them.

```sql
SELECT value, position
FROM range(5) WITH ORDINALITY AS series(value, position)
WHERE value > 1
ORDER BY position DESC;
```

The column list may rename the value alone or both value and position. Integral and temporal progressions support the same syntax, including either side of a join. Empty or null-bound progressions produce no rows. Duplicate column names and excess aliases are rejected.
