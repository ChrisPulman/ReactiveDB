# Calendar arithmetic

Dates, timestamps and times can be shifted by an interval using `+` or `-`. Addition also accepts the interval first. A date shifted by an interval produces a timestamp at midnight before the interval is applied.

```sql
SELECT DATE '2024-01-31' + INTERVAL '1 month';
-- 2024-02-29 00:00:00

SELECT TIMESTAMP '2024-01-31 23:00:00' + INTERVAL '1 month 1 day 2 hours';
-- 2024-03-02 01:00:00
```

Calendar months are applied first, clamping the day to the end of the resulting month when needed. Days follow, then elapsed microseconds. Time arithmetic wraps at midnight and uses the interval's elapsed microseconds. Month and day components do not change a time of day.

Intervals can be added or subtracted component by component. Subtracting timestamps or times returns an interval. Subtracting dates returns a whole number of days. Adding or subtracting an integer and a date shifts the date by that many days, with addition allowed in either order. Null operands produce null.

```sql
SELECT DATE '2024-03-01' - DATE '2024-02-28';
-- 2

SELECT TIME '23:30:00' + INTERVAL '2 hours';
-- 01:30:00
```
