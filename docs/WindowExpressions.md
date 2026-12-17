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
