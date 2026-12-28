# Date differences

`date_diff(unit, start, end)` counts boundaries. `date_sub(unit, start, end)` counts complete units. The aliases are `datediff` and `datesub`. Null arguments return null.

Supported units include millennium, century, decade, year, quarter, month, week, day, hour, minute, second, millisecond and microsecond, including plural and abbreviated forms. TIME operands support hour through microsecond. The week unit of `date_diff` counts the Mondays after the start date up to and including the end date. Temporal values are measured at microsecond precision.

```sql
SELECT date_diff('month', DATE '1992-09-15', DATE '1992-11-14'),
       date_sub('month', DATE '1992-09-15', DATE '1992-11-14');
-- 2, 1
```

Use `isoyear` to count changes in the ISO week-numbering year. For example,
1 January 2021 still belonged to ISO year 2020. The first Monday of ISO year
2021 was 4 January. For `date_sub`, this unit counts complete elapsed years.

```sql
SELECT date_diff('isoyear', DATE '2020-12-31', DATE '2021-01-01'),
       date_diff('isoyear', DATE '2021-01-03', DATE '2021-01-04');
-- 0, 1
```

Inputs use the ranges of .NET `DateOnly`, `TimeOnly` and `DateTime`.
Timezone-aware timestamps and interval operands are outside this implementation.
