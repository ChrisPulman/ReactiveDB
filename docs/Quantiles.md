# Exact quantiles

`quantile_cont(value, fraction)` interpolates between neighboring sorted non-null values. For `n` values and a non-negative fraction `p`, it interpolates at zero-based position `p * (n - 1)`. Integer inputs produce a double, decimal inputs with up to 38 digits produce a decimal, and date interpolation produces a timestamp. Time and timestamp inputs retain their temporal types.

`quantile_disc(value, fraction)` selects an input value without interpolation. `quantile` is an alias for `quantile_disc`. For a non-negative fraction `p`, the zero-based rank is `max(ceil(p * n) - 1, 0)`. Discrete quantiles retain the input type and also support text.

Fractions must be constant and non-null, between -1 and 1 inclusive. Negative fractions select in descending order. A fraction list cannot mix positive and negative values. A list returns results in the same order, including duplicates. An empty or all-null input yields null. `FILTER`, `DISTINCT`, grouping and window frames determine the values seen by each reduction.

```sql
SELECT quantile_cont(v, [0.75, 0.25, 0.75]), quantile_disc(v, 0.5)
FROM (VALUES (1), (2), (3), (4), (NULL)) t(v);
-- [3.25, 1.75, 3.25], 2
```

Use `list_quantile_cont`, `list_quantile_disc`, or `list_quantile` for list values, or pass the aggregate name and fraction to `list_aggregate`, for example `list_aggregate([1,2,3,4], 'quantile_cont', 0.5)`.
