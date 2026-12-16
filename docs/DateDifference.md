# Date differences

`date_diff(unit, start, end)` counts boundaries. `date_sub(unit, start, end)` counts complete units. The aliases are `datediff` and `datesub`. Null arguments return null.

Supported units include millennium, century, decade, year, quarter, month, week, day, hour, minute, second, millisecond and microsecond, including plural and abbreviated forms. TIME operands support hour through microsecond. Week boundary differences use whole seven-day differences between calendar dates. Temporal values are measured at microsecond precision.

```sql
SELECT date_diff('month', DATE '1992-09-15', DATE '1992-11-14'),
       date_sub('month', DATE '1992-09-15', DATE '1992-11-14');
-- 2, 1
```
