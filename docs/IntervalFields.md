# Interval fields

Use `date_part(unit, interval)` to read a component or `date_trunc(unit, interval)` to discard smaller units toward zero. Both functions accept a column as the unit. A named extractor such as `hour(value)` resolves its field when the query binds.

```sql
SELECT year(v), month(v), day(v), hour(v), minute(v), microsecond(v)
FROM (VALUES (INTERVAL '16 months 2 days 27:04:05.678901')) t(v);
-- 1, 4, 2, 27, 4, 5678901
```

Calendar months, days and elapsed microseconds stay independent. Hours can exceed 23. Milliseconds and microseconds include the whole seconds within the current minute.

Supported fields run from millennium, century, decade, year, quarter and month through day, hour, minute, second, millisecond and microsecond. Week truncation keeps multiples of seven days. An interval has no calendar week number.

`epoch(value)` gives seconds using 365.25 days for each complete year and 30 days for each remaining month. Truncating to epoch removes fractional seconds.
