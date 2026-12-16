# Variance and standard deviation

`var_pop` and `var_samp` calculate population and sample variance. `variance` is an alias for `var_samp`. `stddev_pop` and `stddev_samp` calculate the corresponding standard deviations. `stddev` is an alias for `stddev_samp`. Results are double-precision numbers.

Each function ignores null inputs. Empty or all-null inputs return null. With one non-null value, population variance and standard deviation return zero, while their sample counterparts return null. Sample calculations divide by one fewer than the number of non-null values.

```sql
SELECT var_pop(v), var_samp(v), stddev_pop(v), stddev_samp(v)
FROM (VALUES (1), (3), (NULL)) t(v);
-- 1.0, 2.0, 1.0, approximately 1.4142135623730951
```

These functions work with grouping, `DISTINCT`, `FILTER`, and window frames. `list_var_pop`, `list_var_samp`, `list_variance`, `list_stddev_pop`, `list_stddev_samp`, and `list_stddev` apply the same rules to list elements. They are also available by name through `list_aggregate`.
