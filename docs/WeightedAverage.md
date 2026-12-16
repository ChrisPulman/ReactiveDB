# Weighted averages

`weighted_avg(value, weight)` and its alias `wavg` divide the sum of weighted values by the sum of their weights. Rows with a null value or weight are ignored. An empty group returns null. If the accepted weights sum to zero, the result follows floating-point division and can be NaN or infinity.

Both functions support grouping, `DISTINCT`, `FILTER`, aggregate-local `ORDER BY` and window frames. Values are accumulated as doubles using compensated sums.

```sql
SELECT weighted_avg(score, weight) FROM (VALUES (90,2), (80,3), (70,5)) t(score,weight);
-- 77
```
