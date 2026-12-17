# Julian day and epoch fields

Use `julian(value)`, `extract(julian FROM value)` or `date_part('jd', value)` with a DATE or TIMESTAMP. Days begin at midnight. A timestamp includes the elapsed fraction of the day. Times and intervals alone have no Julian day.

```sql
SELECT julian(DATE '1970-01-01');                        -- 2440588
SELECT extract(jd FROM TIMESTAMP '2000-01-01 12:00:00'); -- 2451545.5
SELECT date_part('epoch', TIMESTAMP '1969-12-31 23:59:59.5'); -- -0.5
SELECT date_part(['julian', 'epoch'], current_timestamp);
```

Both fields return double-precision numbers. The epoch field counts seconds from 1970-01-01 for calendar values and from midnight for TIME. Intervals use the same duration rules as `epoch(interval)`. For calendar values, `date_trunc('julian', value)` discards the time and `date_trunc('epoch', value)` discards fractional seconds.
