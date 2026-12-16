# Temporal constructors

`make_date(year, month, day)` builds a date. It also accepts days since 1970-01-01 or a struct with `year`, `month` and `day` fields. `make_time(hour, minute, seconds)` builds a time.

`make_timestamp(year, month, day, hour, minute, seconds)` builds a timestamp. A single argument is microseconds since 1970-01-01. `make_timestamp_ms` accepts milliseconds and `make_timestamp_ns` accepts nanoseconds.

Null arguments propagate. Dates and timestamps use years 1 through 9999.
Fractional seconds round to the nearest microsecond when constructing from
parts. If rounding crosses midnight, a timestamp advances to the following
day. A standalone time must fit within a single day, so 24:00 is invalid.
`make_timestamp_ns` truncates toward zero to whole 100-nanosecond ticks.

```sql
SELECT make_date(2024, 2, 29), make_time(13, 34, 27.123456), make_timestamp(0);
```
