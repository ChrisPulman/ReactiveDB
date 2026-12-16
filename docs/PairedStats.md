# Covariance and regression

The paired aggregates accept arguments in the order `(y, x)`, where `x` is the independent variable and `y` is the dependent variable. A row contributes only when both values are non-null. `regr_count` returns the number of pairs as an unsigned 32-bit integer. The other paired results are double-precision numbers.

`covar_pop` divides the centered cross-product sum by the pair count. `covar_samp` divides by one less. `corr` returns the correlation coefficient. `regr_avgx` and `regr_avgy` return the paired means. `regr_sxx` and `regr_syy` return centered sums of squares, and `regr_sxy` returns the centered cross-product sum. `regr_slope`, `regr_intercept`, and `regr_r2` describe a least-squares line.

```sql
SELECT regr_count(y,x), regr_slope(y,x), regr_intercept(y,x), regr_r2(y,x)
FROM (VALUES (1,3), (2,5), (3,7)) t(x,y);
-- 3, 2.0, 1.0, 1.0
```

With no pairs, `regr_count` returns zero and other results are null. With one pair, population covariance and the centered sums are zero, while sample covariance, intercept, and R² are null. Correlation and slope are NaN when their denominator is zero. If all `x` values are equal, intercept and R² are null. If `x` varies and `y` is constant, R² is one. `DISTINCT` applies to the entire `(y, x)` pair, and `FILTER`, grouping, and window frames select the pairs to include.
