# Reservoir quantiles

`reservoir_quantile(value [, fraction_or_list [, sample_size]])` estimates quantiles from a bounded sample of non-null numeric observations. The fraction defaults to `0.5` and must be between 0 and 1 inclusive. Supply a list of fractions to return a list of estimates in the same order. The sample size defaults to 8192 and must be a positive integer.

The sample is sorted and, for each fraction `q`, the value at zero-based rank `floor((n - 1) * q)` is returned, where `n` is the sample count. When all observations fit in the sample, the result is computed from all of them. For larger inputs the result can vary between executions. An empty or all-null input returns null.

```sql
SELECT reservoir_quantile(v),
       reservoir_quantile(v, [0.25, 0.5, 0.75], 100)
FROM (VALUES (1), (2), (3), (4), (NULL)) t(v);
-- 2, [1, 2, 3]
```

Grouping and window frames determine the observations included in each estimate. Each group has its own sample. Using `DISTINCT` also requires space for the set of unique values.

```sql
SELECT category, reservoir_quantile(reading, 0.95)
FROM observations
GROUP BY category;

SELECT observed_at,
       reservoir_quantile(reading, 0.5, 100) OVER (
           ORDER BY observed_at ROWS BETWEEN 9 PRECEDING AND CURRENT ROW
       ) AS rolling_median
FROM observations;
```

For list values, use `list_reservoir_quantile` or the named list aggregate.

```sql
SELECT list_reservoir_quantile([1, 2, 3, 4], 0.5),
       list_aggregate([1, 2, 3, 4], 'reservoir_quantile', 0.5, 100);
-- 2, 2
```

For a typed numeric stream, pass the fraction, sample size and cancellation token to `ReservoirQuantileAsync`. The result has the input numeric type and is nullable for an empty stream.

```csharp
using ReactiveDB;

int[] samples = [4, 1, 3, 2];
var readings = samples.ToAsyncEnumerable();
int? median = await readings.ReservoirQuantileAsync(0.5m, 8192, CancellationToken.None);
// median is 2
```
