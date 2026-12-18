# Epoch conversions

`epoch` returns elapsed seconds as a double. `epoch_ms`, `epoch_us` and `epoch_ns` return integer milliseconds, microseconds and nanoseconds. Dates and timestamps are measured from 1970-01-01 00:00:00, while times are measured from midnight.

```sql
SELECT epoch(TIMESTAMP '1970-01-01 00:00:01.5');
-- 1.5

SELECT epoch_us(TIMESTAMP '1970-01-01 00:00:01.5');
-- 1500000
```

For intervals, `epoch` uses 365.25 days per complete year and 30 days per remaining month. The integer unit functions use 30 days per month. Integer results outside the signed 64-bit range raise an overflow error. Timestamp milliseconds round to the nearest millisecond, with midpoint ties away from the epoch. Time and interval milliseconds discard finer units toward zero. Timestamp microseconds use mathematical floor, including nanosecond values before the epoch.

`epoch_ms` accepts integer milliseconds and returns a timestamp. `to_timestamp` accepts numeric seconds, including fractions, and rounds to microseconds with ties to even. The resulting timestamp represents the UTC epoch calculation as an unzoned value. `make_timestamp` and `make_timestamp_ns` construct timestamps from microseconds and nanoseconds respectively. Null arguments produce null. Exact nanosecond round trips and CLR projections are described in [Nanosecond epoch conversion](nanosecond-epoch.md).

```sql
SELECT epoch_ms(1500), to_timestamp(1.5);
-- both return 1970-01-01 00:00:01.5
```
