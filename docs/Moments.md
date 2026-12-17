# Skewness and kurtosis

`skewness(value)` returns sample-corrected skewness. `kurtosis(value)` returns bias-corrected excess kurtosis and `kurtosis_pop(value)` returns population excess kurtosis.

Null inputs are ignored. Skewness needs at least three values, sample kurtosis needs four and population kurtosis needs two. Constant inputs return null. The operations work as grouped or window aggregates and as `list_skewness`, `list_kurtosis` and `list_kurtosis_pop`.

Use aggregate-local `ORDER BY` to choose the order in which inputs are accumulated. This can affect rounding for floating-point values.

```sql
SELECT skewness(i), kurtosis(i), kurtosis_pop(i) FROM range(1,5) r(i);
-- 0, -1.2, -1.36
```
