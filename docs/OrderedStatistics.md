# Median and mode

Use `median` to find the middle value and `mode` to find the most frequent value.
Both ignore nulls and return null when there are no non-null inputs.

```sql
SELECT median(v), mode(v ORDER BY v DESC)
FROM (VALUES (1), (1), (4), (4), (NULL)) t(v);
-- 2.5, 4
```

For a tie, mode takes the first tied value in input order. Use an aggregate
`ORDER BY` to specify which value should win. The example chooses the largest.
For even counts, median averages the middle numeric pair, keeps decimal
results for decimals and selects the lower middle value for text.
The midpoint of two dates may include a time of day.

## Moving windows

```sql
SELECT i, median(v) OVER (
    ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW
) AS moving_median
FROM (VALUES (1, 2), (2, 8), (3, 4)) t(i, v)
ORDER BY i;
-- (1, 2), (2, 5), (3, 6)
```

## Lists and ranges

```sql
SELECT list_median([1, NULL, 2, 3]), list_mode([2, 3, 3, 2, NULL]);
-- 2, 2

SELECT median(i), mode(i) FROM range(4) t(i);
-- 1.5, 0
```

The equivalent generic list operations are `list_aggregate(values_list, 'median')`
and `list_aggregate(values_list, 'mode')`.
