# Window expressions in projections

Window results can appear inside scalar expressions. List indexing starts at one, so this query returns `10` for each row. The second frame contains both values and its first element is still `10`.

```sql
SELECT (list(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW))[1] AS f
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

Arithmetic can combine window results with source columns. This query returns `(1, 10, 20)` and `(2, 20, 50)` in order.

```sql
SELECT i, v, v + sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS adjusted
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

Ordinary columns, direct window results and expressions around window results can share a projection. You can reference a computed alias in `QUALIFY` and `ORDER BY`. To apply a window to grouped rows, put the grouping query in a derived table first.

```sql
SELECT i, row_number() OVER (ORDER BY i) AS position,
       2 * sum(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS doubled_total
FROM (VALUES (1, 10), (2, 20)) t(i, v)
ORDER BY i
```

## Row-dependent offsets

`lag` and `lead` evaluate the distance and default using the current row.
A distance of zero returns that row's value. Positive distances count backward
for `lag` and forward for `lead` within the current partition. With
`IGNORE NULLS`, a positive distance counts only non-null values.

```sql
SELECT k, lag(v, distance, -k) OVER (ORDER BY k) AS previous
FROM (VALUES (1, 10, 0), (2, 20, 1), (3, 30, 5)) t(k, v, distance)
ORDER BY k;
```

The result column contains 10, 10 and −3. The third row requests a position
outside the partition, so its own default is used. Offsets must be integral
and within 0 through 2,147,483,647. Null, negative, fractional and oversized
offsets raise a format error.
