# Ordered-set aggregates

Use `percentile_cont(fraction) WITHIN GROUP (ORDER BY expression)` for an interpolated percentile, and `percentile_disc(fraction) WITHIN GROUP (ORDER BY expression)` for a value selected from the input. Fractions may be a scalar or a list, must be constant and non-null, and must be between 0 and 1 inclusive. List results preserve the order and duplicates of the supplied fractions.

Specify `ASC` or `DESC` to choose the ordering. The fraction is measured from the beginning of that ordering. Fraction zero selects the minimum for ascending order and the maximum for descending order. Null input values are ignored regardless of `NULLS FIRST` or `NULLS LAST`. An empty or all-null group yields null.

```sql
SELECT percentile_cont(0.25) WITHIN GROUP (ORDER BY value DESC),
       percentile_disc(0.5) WITHIN GROUP (ORDER BY value)
FROM (VALUES (1), (2), (3), (4)) t(value);
-- 3.25, 2
```

`mode() WITHIN GROUP (ORDER BY expression)` returns the most frequent non-null value. When values have equal frequency, it chooses the first in the requested ordering. Each ordered-set aggregate accepts exactly one ordering expression and can use `FILTER` and grouping.
