# FILL

`FILL(value) OVER (ORDER BY coordinate)` fills null samples by linear interpolation. It extrapolates at partition edges using the nearest two distinct anchors. Exactly one ordering expression is required. It can instead appear inside the call as `FILL(value ORDER BY coordinate) OVER ()`. Window frame bounds do not limit interpolation.

Consider a telemetry table containing `(device, tick, reading)` rows `('A', 0, 10)`, `('A', 1, NULL)`, and `('A', 2, 30)`.

```sql
SELECT device, tick, reading,
       FILL(reading) OVER (PARTITION BY device ORDER BY tick) AS filled
FROM telemetry
ORDER BY device, tick;
```

The filled readings are 10, 20, and 30. Existing non-null samples are returned unchanged. A null coordinate cannot be filled, and a partition with fewer than two distinct non-null sample coordinates retains nulls. When anchors share a coordinate, the first non-null sample at that coordinate is used as the anchor. An extrapolated or interpolated result that cannot be represented in the sample type remains null.

To return only gaps, use the original column in `QUALIFY`. The predicate runs
after interpolation and before the final sort. A projected alias takes
precedence when it has the same name as an input column.

```sql
SELECT device, tick,
       FILL(reading) OVER (PARTITION BY device ORDER BY tick) AS estimate
FROM telemetry
QUALIFY reading IS NULL AND estimate IS NOT NULL
ORDER BY device, tick;
```

## Coordinates and exact numeric samples

Coordinates use bounded decimal arithmetic. Numeric coordinates must be representable as decimals. Temporal coordinates use their underlying day or tick values, as appropriate. For example, a decimal coordinate of `0.5` falls midway between `0.0` and `1.0`:

```sql
SELECT position, FILL(measurement ORDER BY position) OVER () AS filled
FROM measurements
ORDER BY position;
```

With `measurement` values 100, NULL, and 200 at positions 0.0, 0.5, and 1.0, the middle result is 150. The sample values can include `BigInteger`, `Int128`, `UInt128`, and `ExactDecimal` values supplied by a typed source. Exact samples do not need to fit in the coordinate's decimal range. For example, three positions 0, 1, and 2 with exact integer samples `1000000000000000000000000000000`, NULL, and `1000000000000000000000000000002` yield `1000000000000000000000000000001` in the middle. Similarly, exact decimal samples `100000000000000000000000000000.10`, NULL, and `100000000000000000000000000000.30` yield `100000000000000000000000000000.20`.

## Temporal samples

Typed telemetry columns can also contain temporal values. For example, with positions 0, 1, and 2 and timestamps `2026-01-01 12:00:00`, NULL, and `2026-01-01 12:00:02`:

```sql
SELECT position, FILL(observed_at) OVER (ORDER BY position) AS filled_time
FROM timestamp_samples
ORDER BY position;
```

The middle result is `2026-01-01 12:00:01`. Temporal interpolation uses the precision of the sample type: ticks for date/time values and nanoseconds for nanosecond timestamps. `DateOnly` samples interpolate by day and `TimeOnly` samples by time ticks. For `DateTimeOffset`, interpolation uses UTC instants and the result retains the left anchor's offset. Thus `2026-01-01 10:00:00+02:00` and `2026-01-01 14:00:00+04:00` have midpoint `2026-01-01 11:00:00+02:00`.

Intervals interpolate their months, days, and microseconds separately. A month counts as 30 days only for comparing interval coordinates. `TimeWithOffset` samples can also be filled. For example, a table with a typed `elapsed` interval or `clock` time-with-offset column can use:

```sql
SELECT position,
       FILL(elapsed) OVER (ORDER BY position) AS filled_elapsed,
       FILL(clock) OVER (ORDER BY position) AS filled_clock
FROM timed_samples
ORDER BY position;
```

Each execution caches value and coordinate expressions once per partition, indexes distinct anchors by row offset, skips sorting when anchors are already ascending, and uses binary search for missing samples. The cache belongs to the execution and observes cancellation.
