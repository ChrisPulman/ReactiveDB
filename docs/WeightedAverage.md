# Weighted averages

`weighted_avg(value, weight)` and its alias `wavg` divide the sum of weighted values by the sum of their weights. Rows with a null value or weight are ignored. An empty group returns null. If the accepted weights sum to zero, the result follows floating-point division and can be NaN or infinity.

Both functions support grouping, `DISTINCT`, `FILTER`, aggregate-local `ORDER BY` and window frames. Values are accumulated as doubles using compensated sums.

```sql
SELECT weighted_avg(score, weight) FROM (VALUES (90,2), (80,3), (70,5)) t(score,weight);
-- 77
```

## Batch execution

Direct table scans can evaluate both arguments as integer or DOUBLE columns, or
as supported arithmetic expressions over those columns. This includes signed
integers through BIGINT and unsigned integers through UINTEGER. A query can
combine weighted averages with ordinary aggregates and exact integer statistics.

```sql
SELECT sensor, wavg(reading, confidence) AS estimate,
       weighted_avg(reading + 1, confidence * 2) FILTER (WHERE active = 1) AS adjusted
FROM telemetry
WHERE confidence > 0
GROUP BY sensor;
```

Each group retains its running numerator, denominator and compensations across
batches. Aliases with identical arguments and masks share these totals. The
aggregate filter selects pairs within a group, so groups with no accepted pairs
still appear with a null weighted mean. With complete pairs, a zero numerator and
denominator produce NaN. A nonzero numerator divided by zero produces infinity.

Aggregate-local ordering and distinct pairs use the row implementation to
preserve sorting and duplicate handling. Window frames keep their window evaluator.

## Local measurements

`SqlWeightedBatchBenchmarks` computes a direct weighted mean and one with
arithmetic arguments over 8,192 interleaved readings. The grouped case uses two
sensors and selects one with HAVING. Setup checks both results on both paths.
Each cell gives the mean duration and allocated memory per query.

| Windows x64 Release | Grouping | Row engine | Batch execution |
| --- | --- | ---: | ---: |
| .NET 10 | Global | 2.765 ms / 406.84 KB | 1.502 ms / 25.57 KB |
| .NET 10 | Sensor | 3.463 ms / 429.92 KB | 2.033 ms / 49.27 KB |
| .NET 11 | Global | 2.419 ms / 407.05 KB | 1.380 ms / 26.47 KB |
| .NET 11 | Sensor | 2.990 ms / 430.08 KB | 1.739 ms / 50.01 KB |

BenchmarkDotNet ran in process with five warmups and 15 measured iterations
while other verification jobs were active. These figures describe this fixture
and do not establish a release threshold.
