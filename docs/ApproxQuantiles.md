# Approximate quantiles

Use `approx_quantile` to estimate several percentiles with one T-Digest per group. Pass a probability from zero to one or a list of probabilities. A list preserves the requested order and duplicates.

```sql
SELECT service, approx_quantile(ms, [0.5, 0.95, 0.99]) AS latency
FROM (VALUES ('api', 10), ('api', 20), ('api', 30), ('api', NULL)) t(service, ms)
GROUP BY service
```

The result for `api` is `[20, 30, 30]`. The aggregate also supports `FILTER` and window frames. For an existing list, use `list_approx_quantile([10,20,30], 0.5)` or `list_aggregate([10,20,30], 'approx_quantile', 0.5)`.

## Numeric streams

```csharp
using ReactiveDB;

int[] samples = [10, 20, 30];
var readings = samples.ToAsyncEnumerable();
double? median = await readings.ApproxQuantileAsync(0.5, CancellationToken.None);
```

The stream operator returns a nullable double. SQL also accepts dates, times and timestamps. Integral estimates round halfway values away from zero. Nulls and nonfinite observations are ignored. A group without finite observations yields null.

Each digest grows to at most 2,048 slots for buffered observations and weighted centroids. The estimate depends on input order and uses double precision. Large integers, decimals and timestamp ticks can lose precision. Use `quantile_disc` when the result must be an observed value, or `quantile_cont` for exact rank interpolation.
